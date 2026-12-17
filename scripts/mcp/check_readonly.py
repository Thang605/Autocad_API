"""Kiểm tra stdio và đọc đúng một DWG đang mở. Không mở, zoom, reload hoặc lưu DWG."""
import argparse
import asyncio
import json
import os
from pathlib import Path
import sys
from tempfile import TemporaryDirectory

from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client

from autocad_stdio import DEFAULT_SERVER, ROOT
from civil_session import CivilSession, SessionError, identity


async def run_smoke(session, document, server=DEFAULT_SERVER, *, materials=False):
    before = session.health()
    if not session.readonly or before['access_mode'] != 'ReadOnly' or before.get('cmdactive') != 0:
        raise SessionError('not_idle_readonly', 'Cần Bridge ReadOnly, không bận lệnh.')
    session.handshake(before)
    with TemporaryDirectory() as temp:
        env = dict(LOCALAPPDATA=str(session.path.parent.parent), PYTHONUTF8='1', PYTHONIOENCODING='utf-8',
                   AUTOCAD_MCP_BRIDGE_URL=f'http://127.0.0.1:{session.port}',
                   AUTOCAD_MCP_CSHARP_DIR=str(ROOT), AUTOCAD_MCP_OUTPUT_DIR=temp, AUTOCAD_MCP_RUNTIME_DIR=temp)
        params = StdioServerParameters(command=sys.executable, env=env,
            args=['-B', str(Path(__file__).with_name('autocad_stdio.py')), '--readonly', '--pid',
                  str(before['pid']), '--server', str(server)])
        async with stdio_client(params) as streams, ClientSession(*streams) as client:
            await client.initialize()
            catalog = await client.list_tools()
            expected = {p.stem for p in (ROOT / '.agent' / 'mcp_schemas').glob('*.json')}
            if {t.name for t in catalog.tools} != expected or len(catalog.tools) != 14:
                raise SessionError('catalog_changed', 'Danh sách công cụ khác danh mục dự án.')
            print('MCP tools/list: 14/14')

            async def call(name, **kwargs):
                result = await client.call_tool(name, dict(document_name=document, **kwargs))
                # SDK MCP 1.x dùng isError, 2.x dùng is_error.
                failed = result.is_error if hasattr(result, 'is_error') else result.isError
                if failed or not result.content:
                    raise SessionError('tool_error', name)
                payload = json.loads(result.content[0].text)
                if payload.get('status') not in ('ok', 'success', 'connected'):
                    raise SessionError('tool_rejected', name)
                print('PASS', name, kwargs.get('mode', kwargs.get('action', '')))
                return payload

            first = await call('autocad_status', auto_launch=False)
            names = [str(first.get(k) or '').casefold() for k in ('active_document', 'full_path')]
            if (document.casefold() not in names and
                    not any(Path(n).name.casefold() == document.casefold() for n in names)):
                raise SessionError('document_mismatch', 'Bản vẽ phản hồi không khớp.')
            if (first.get('access_mode') != 'ReadOnly' or not first.get('document_id') or
                    identity(first)[:3] != identity(before)[:3] or 'revision' not in first):
                raise SessionError('target_changed', 'Thiếu dữ liệu nhận dạng đúng phiên hoặc bản vẽ.')
            await call('autocad_inspect_drawing', mode='summary', max_entities=10)
            await call('civil3d_inspect', action='summary', summary_only=True, max_items=10)
            await call('civil3d_property_sets', action='list_definitions', include_cells=False)
            await call('civil3d_automate', action='list_schedule_styles')
            if materials:
                action = 'audit_subassembly_materials'
                tool = next(t for t in catalog.tools if t.name == 'civil3d_inspect')
                if action not in (tool.description or ''):
                    raise SessionError('audit_not_advertised', 'Kiểm tra vật liệu chưa có trong mô tả MCP.')
                audit = await call('civil3d_inspect', action=action, page=1, page_size=5)
                stats = audit.get('summary') or {}
                rows = audit.get('rows')
                if (audit.get('action') != action or audit.get('read_only') is not True or
                        any(audit.get(k) != first.get(k) for k in ('document_id', 'revision', 'build_id')) or
                        not isinstance(rows, list) or not 0 <= len(rows) <= 5 or
                        not isinstance(stats.get('row_count'), int) or len(rows) != min(stats['row_count'], 5) or
                        stats['row_count'] != sum(stats.get(k, -1) for k in ('assigned', 'missing', 'unverified')) or
                        any(not {'assembly', 'subassembly', 'shape_code', 'material', 'status'} <= row.keys()
                            for row in rows)):
                    raise SessionError('audit_contract', 'Sai phiên hoặc sai cấu trúc bảng kiểm tra vật liệu.')
            last = await call('autocad_status', auto_launch=False)
            keys = ('document_id', 'revision', 'modelspace_entity_count', 'full_path', 'access_mode')
            if any(last.get(k) != first.get(k) for k in keys) or identity(session.health()) != identity(before):
                raise SessionError('drawing_changed', 'Phiên hoặc chỉ số bản vẽ thay đổi trong lúc kiểm tra.')
            print('PASS: cùng phiên, document_id, revision và số đối tượng ModelSpace.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--document', required=True)
    parser.add_argument('--pid', type=int, required=True)
    parser.add_argument('--port', type=int, default=18888)
    parser.add_argument('--materials', action='store_true', help='Kiểm tra thêm hợp đồng bảng vật liệu trên bản TEST.')
    args = parser.parse_args()
    if not args.document.strip() or args.pid <= 0:
        parser.error('Cần tên DWG và PID cụ thể.')
    session = CivilSession(f'http://127.0.0.1:{args.port}', Path(os.environ['LOCALAPPDATA']) / 'Civil3D_Tools_MCP',
                           args.pid, readonly=True)
    try:
        asyncio.run(run_smoke(session, args.document, materials=args.materials))
    except (SessionError, ExceptionGroup) as exc:
        while isinstance(exc, ExceptionGroup):
            exc = exc.exceptions[0]
        if isinstance(exc, SessionError):
            print('STOP:', exc.code, str(exc))
        else:
            print('STOP:', type(exc).__name__)
        return 2
    return 0


if __name__ == '__main__':
    sys.exit(main())
