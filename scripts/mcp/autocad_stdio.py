"""Điểm vào stdio của autocad-mcp. Dùng lại schema và nghiệp vụ từ server Python hiện có."""
import argparse
import asyncio
from functools import wraps
import importlib.util
import json
import os
from pathlib import Path
import subprocess
import sys
import uuid
from typing import Optional

from mcp.types import ToolAnnotations

from civil_session import CivilSession, SessionError, identity
from survey_preview import FORMATS, MAX_CHARS, MAX_POINTS, preview_survey

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_SERVER = ROOT.parents[1] / '11.Autocad Drawing' / 'autocad_mcp_server.py'


def load_server(path):
    spec = importlib.util.spec_from_file_location('autocad_mcp_server', path)
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


def reload_plugin(session, run_command):
    # Không tập lệnh COM, không chạy lệnh ngầm trên DWG active khi DLL vừa thay đổi.
    if run_command:
        return {'status': 'error', 'error_code': 'post_command_disabled', 'nothing_ran': True,
                'message': 'Bỏ run_command_after_reload; kiểm tra bản vẽ và quyền mới trước khi chạy lệnh riêng.'}
    if session.readonly:
        return {'status': 'error', 'error_code': 'reload_forbidden', 'nothing_ran': True}
    op_id = uuid.uuid4().hex
    submitted = False
    try:
        before = session.health()
        if before.get('cmdactive') != 0 or before.get('queue', {}).get('has_in_flight') or before.get('queue', {}).get('queued'):
            raise SessionError('bridge_busy', 'Chờ lệnh và hàng đợi hoàn tất trước khi reload.')
        if before.get('access_mode') != 'FullAccess':
            raise SessionError('reload_forbidden', 'Chỉ cho phép reload trong phiên thử nghiệm FullAccess.', 403)
        session.handshake(before)
        marker = ROOT / 'last_dll.txt'
        previous = marker.read_bytes() if marker.exists() else None
        result = subprocess.run(['powershell.exe', '-NoProfile', '-File', str(ROOT / 'BuildProject.ps1')],
                                cwd=ROOT, capture_output=True, timeout=300)
        if result.returncode or not marker.exists() or marker.read_bytes() == previous:
            return {'status': 'build_failed', 'exit_code': result.returncode}
        dll = Path(marker.read_text(encoding='utf-8-sig').strip()).resolve(strict=True)
        if not dll.is_relative_to(ROOT) or dll.suffix.lower() != '.dll' or not dll.is_file():
            raise SessionError('invalid_dll', 'Đường dẫn DLL không thuộc checkout này.')
        response = session.request('POST', '/reload', {'dll_path': str(dll), 'operation_id': op_id},
                                   timeout=15, is_mutation=True, expected=identity(before))
        if response['kind'] == 'http_error':
            return {'status': 'error', 'operation_id': op_id, 'verified': False,
                    'error_code': (response.get('data') or {}).get('error_code', 'reload_rejected')}
        submitted = True
        if response['kind'] != 'ok' or response['http_status'] != 202 or response['data'].get('status') != 'submitted':
            raise SessionError('reload_unverified', 'Không có xác nhận nhận lệnh. Không gửi lại.')
        current = session.verify_reload(before, expected_assembly=dll.stem)
        return {'status': 'success', 'verified': True, 'operation_id': op_id,
                'previous_build_id': before['build_id'], 'build_id': current['build_id'],
                'pid': current['pid'], 'port': current['port'], 'access_mode': current['access_mode'],
                'started_utc': current['started_utc']}
    except SessionError as exc:
        return {'status': 'reload_unverified' if submitted else 'error', 'verified': False,
                'error_code': exc.code, 'message': str(exc), 'operation_id': op_id,
                'requires_reconcile': submitted}
    except (OSError, subprocess.SubprocessError) as exc:
        return {'status': 'error', 'error_code': type(exc).__name__, 'verified': False}


def tool_hints(name, readonly):
    # Các công cụ đa tác vụ có thể ghi: không tự gắn nhãn an toàn theo tên hoặc tham số mặc định.
    reading = name in ('autocad_status', 'autocad_inspect_drawing') or (readonly and name == 'civil3d_inspect')
    return ToolAnnotations(readOnlyHint=reading, destructiveHint=not reading,
                           idempotentHint=reading, openWorldHint=not reading)


def add_resources(mcp, session):
    @mcp.resource('civil3d://capabilities', mime_type='application/json')
    def capabilities() -> str:
        """Khả năng của bộ kết nối, không yêu cầu Civil 3D. Không đại diện cho quyền Bridge."""
        return json.dumps({'readonly': session.readonly, 'preview_survey_csv': {
            'tool': 'civil3d_automate', 'formats': FORMATS, 'max_points': MAX_POINTS,
            'max_chars': MAX_CHARS, 'dry_run': True, 'requires_bridge': False}})

    @mcp.resource('civil3d://status', mime_type='application/json')
    def bridge_status() -> str:
        """Xác thực phiên Bridge, không đọc bản vẽ, không tự khởi động CAD."""
        result = {'readonly': session.readonly, 'connected': False}
        try:
            h = session.health()
            # Không dùng nhánh tương thích /status của handshake vì có thể đọc DWG đang mở.
            if h.get('session_api') != 1:
                result['error_code'] = 'session_api_required'
            else:
                session.handshake(h)
                result.update(connected=True, pid=h['pid'], port=h['port'], access_mode=h['access_mode'],
                              cmdactive=h.get('cmdactive') if type(h.get('cmdactive')) is int else None)
        except SessionError as exc:
            # Không chuyển tiếp thông điệp/chi tiết xác thực do máy chủ trả về.
            result['error_code'] = exc.code if exc.code in (
                'bridge_unavailable', 'pid_changed', 'session_changed', 'readonly_required',
                'session_missing', 'stale_session', 'token_conflict', 'invalid_session') else 'authentication_failed'
        return json.dumps(result)


def convert_stations(session, document_name=None, alignment_name=None, params=None, **other):
    # Server gốc coi action mới là ghi. Chỉ nhận chính xác hợp đồng đọc này qua transport đã ghép phiên.
    # CivilSession kiểm tra cặp chế độ của bộ kết nối và Bridge trước mỗi lần gửi.
    if not (document_name or '').strip() or not (alignment_name or '').strip():
        return {'status': 'error', 'error_code': 'target_required', 'nothing_ran': True}
    allowed = {'stations', 'points', 'expected_units', 'expected_coordinate_system'}
    if any(other.values()) or not isinstance(params, dict) or params.keys() - allowed:
        return {'status': 'error', 'error_code': 'invalid_params', 'nothing_ran': True}
    payload = dict(params, action='station_offset_convert', document_name=document_name, alignment_name=alignment_name)
    result = session.request('POST', '/civil', payload)
    data = result.get('data')
    if result['kind'] == 'ok' and isinstance(data, dict) and data.get('action') == payload['action']:
        return data
    if isinstance(data, dict) and data.get('status') == 'error':
        return data
    return {'status': 'error', 'error_code': 'station_query_failed'}


def configure(server, session):
    # Duy nhất một transport cho cả 14 tool. Lỗi phiên không khởi chạy, đổi tiến trình hay NETLOAD qua COM.
    def no_com(*args, **kwargs):
        raise RuntimeError('Không dùng COM dự phòng. Mở đúng bản vẽ và Bridge trong Civil 3D.')

    server._http_bridge_request = session.request
    server._get_autocad_com = no_com
    server._bootstrap_bridge_via_com = no_com

    def autocad_build_and_reload(run_command_after_reload: Optional[str] = None) -> str:
        """Build rồi gửi một reload có xác thực. Không chấp nhận lệnh chạy kèm; xác minh lại DWG riêng."""
        return json.dumps(reload_plugin(session, run_command_after_reload), ensure_ascii=False)

    def autocad_status(auto_launch: bool = False, document_name: Optional[str] = None,
                       operation_id: Optional[str] = None) -> str:
        """Đọc trạng thái Bridge/DWG hoặc tra operation_id. auto_launch chỉ để tương thích, không mở CAD."""
        return server.autocad_status(auto_launch=False, document_name=document_name, operation_id=operation_id)

    def disabled(tool):
        @wraps(tool)
        def reject(*args, **kwargs):
            return json.dumps({'status': 'error', 'error_code': 'read_only', 'nothing_ran': True})
        return reject

    # Giữ nguyên schema và 14 tên tool; công bố thêm action trên công cụ kiểm tra sẵn có.
    @wraps(server.civil3d_inspect)
    def civil3d_inspect(*args, **kwargs):
        return server.civil3d_inspect(*args, **kwargs)

    civil3d_inspect.__doc__ = (server.civil3d_inspect.__doc__ or '') + (
        "\n    - action='audit_subassembly_materials': chỉ đọc (Bridge ReadOnly hoặc FullAccess). "
        "Assembly → Subassembly → Shape Code → vật liệu QTO → trạng thái. "
        "document_name chính xác, target_name là tên Assembly; summary_only, page, page_size. "
        "Đọc cả warnings, reason và display; không coi style là vật liệu QTO.")

    @wraps(server.civil3d_automate)
    def civil3d_automate(action, *args, **kwargs):
        if action.strip().lower() == 'station_offset_convert':
            return json.dumps(convert_stations(session, **kwargs), ensure_ascii=False)
        if action.strip().lower() == 'preview_survey_csv':
            # Action cục bộ, không chuyển tiếp params, đường dẫn hoặc tùy chọn ghi cho server gốc.
            return json.dumps(preview_survey(kwargs.get('params')), ensure_ascii=False)
        return server.civil3d_automate(action, *args, **kwargs)

    civil3d_automate.__doc__ = (server.civil3d_automate.__doc__ or '') + (
        "\n    - action='preview_survey_csv': kiểm tra trong bộ nhớ, kể cả khi CAD tắt; không nhập điểm. "
        "params gồm format='PENZD' hoặc 'PNEZD', csv_text (5 cột, dấu phẩy, không tiêu đề), "
        "tùy chọn expected_bounds=[minE,minN,maxE,maxN]. Không đọc tệp; không xác minh đơn vị/CRS."
        "\n    - action='station_offset_convert': chỉ đọc (Bridge ReadOnly hoặc FullAccess), bắt buộc document_name và alignment_name chính xác. params.points=[[X,Y]], params.stations=[s,{station,offset}]; tổng 1–1000. params.expected_units mặc định Meters khi đổi; params.expected_coordinate_system tùy chọn, so khớp toàn mã. query_elevation chỉ kiểm hai trường khi được truyền; bắt buộc document_name và surface_name hoặc profile_name, kèm alignment_name nếu dùng stations hoặc profile_name. Kiểm tra error_code từng dòng.")
    replacements = [autocad_build_and_reload, autocad_status, civil3d_inspect, civil3d_automate]
    if session.readonly:
        # Chặn trước cả I/O phía Python (preview, LISP, build), không chỉ chặn HTTP.
        blocked = ('autocad_manage_document', 'autocad_draw_primitives', 'autocad_draw_annotations',
                   'autocad_draw_layer_and_block', 'autocad_draw_table', 'autocad_draw_road_cross_section',
                   'autocad_execute_lisp', 'autocad_export_preview')
        replacements.extend(disabled(getattr(server, name)) for name in blocked)
    overrides = {fn.__name__: fn for fn in replacements}
    # Dùng API đăng ký công khai, giữ title và chữ ký của 14 công cụ từ server gốc.
    catalog = asyncio.run(server.mcp.list_tools())
    for tool in catalog:
        fn = overrides.get(tool.name) or getattr(server, tool.name)
        server.mcp.remove_tool(tool.name)
        server.mcp.add_tool(fn, name=tool.name, title=tool.title,
                            annotations=tool_hints(tool.name, session.readonly))
    add_resources(server.mcp, session)
    return server.mcp


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--server', type=Path, default=DEFAULT_SERVER)
    parser.add_argument('--readonly', action='store_true', help='Yêu cầu cả Bridge ở ReadOnly')
    parser.add_argument('--pid', type=int, default=os.environ.get('AUTOCAD_MCP_PID'))
    args = parser.parse_args()
    directory = Path(os.environ['LOCALAPPDATA']) / 'Civil3D_Tools_MCP'
    url = os.environ.get('AUTOCAD_MCP_BRIDGE_URL', 'http://127.0.0.1:18888')
    session = CivilSession(url, directory, args.pid, args.readonly)
    server = load_server(args.server)
    configure(server, session).run()


if __name__ == '__main__':
    main()
