"""Kết nối loopback của Civil 3D. Không dò cổng, không COM, không giữ token giữa các lệnh."""
import http.client
import json
import os
import re
import threading
import time
from pathlib import Path


class SessionError(Exception):
    def __init__(self, code, message, status=409):
        super().__init__(message)
        self.code, self.status = code, status

    def result(self):
        return {'kind': 'http_error', 'http_status': self.status, 'error': str(self),
                'data': {'status': 'error', 'error_code': self.code, 'message': str(self), 'nothing_ran': True}}


def identity(data):
    return tuple(data.get(k) for k in ('pid', 'port', 'build_id', 'started_utc'))


def read_route(method, route, payload):
    if method == 'GET':
        return route in ('/health', '/session', '/status', '/inspect', '/operation')
    if method != 'POST' or not isinstance(payload, dict):
        return False
    action = payload.get('action')
    if route == '/bulk':
        return action in ('summary', 'select_where', 'dimension_truth')
    if route == '/propsets':
        return action in ('list_definitions', 'get_values', 'list_schedule_styles', 'list_schedule_tables')
    if route != '/civil' or any(payload.get(k) for k in (
            'rebuild', 'clone_to_name', 'draw_acad_table', 'export_csv_path')):
        return False
    return action in ('summary', 'inspect_all', 'inspect', 'all', 'station_offset_convert', 'query_elevation', 'surface_elevation',
                      'query_surface_elevation', 'audit_subassembly_materials', 'list_subassembly_catalog', 'list_property_sets',
                      'get_property_sets', 'list_schedule_styles', 'list_schedule_tables', 'style_impact',
                      'stake_report', 'check_surfaces')


class CivilSession:
    def __init__(self, url, directory, pid=None, readonly=False):
        match = re.fullmatch(r'http://127\.0\.0\.1:([0-9]{1,5})/?', url)
        if not match or not 1024 <= int(match[1]) <= 65535:
            raise ValueError('Chỉ nhận http://127.0.0.1:<cổng Bridge>')
        self.port = int(match[1])
        self.path = Path(directory) / f'bridge_session_{self.port}.json'
        self.pid = int(pid) if pid else None
        self.readonly = readonly
        self.lock = threading.Lock()

    def _send(self, method, endpoint, payload, timeout, token=None):
        # HTTPConnection không đi theo redirect, không chuyển header sang host khác.
        connection = http.client.HTTPConnection('127.0.0.1', self.port, timeout=timeout)
        headers = {'Accept': 'application/json'}
        if token:
            headers['Authorization'] = 'Bearer ' + token
        body = None
        if payload is not None:
            body = json.dumps(payload, ensure_ascii=False).encode('utf-8')
            headers['Content-Type'] = 'application/json; charset=utf-8'
        try:
            connection.request(method, endpoint, body, headers)
            with connection.getresponse() as response:
                status = response.status
                raw = response.read()
                try:
                    data = json.loads(raw) if raw else None
                except (ValueError, UnicodeError):
                    data = None
                if not isinstance(data, dict):
                    data = {'status': 'error', 'error_code': 'invalid_response', 'message': 'Phản hồi không phải JSON.'}
                    if 200 <= status < 300:
                        raise http.client.HTTPException('Invalid response')
                ok = 200 <= status < 300
                return {'kind': 'ok' if ok else 'http_error', 'http_status': status,
                        'data': data, 'error': None if ok else data.get('message', f'HTTP {status}')}
        except (OSError, http.client.HTTPException) as exc:
            # Không cho phép logic dự phòng coi mất phản hồi là chưa từng gửi yêu cầu.
            return {'kind': 'timeout_unknown', 'http_status': None, 'data': None, 'error': type(exc).__name__}
        finally:
            connection.close()

    def health(self, timeout=2):
        reply = self._send('GET', '/health', None, timeout)
        h = reply.get('data') or {}
        pid, port, build, start = identity(h)
        if (reply['kind'] != 'ok' or h.get('status') != 'ok' or h.get('auth_required') is not True
                or type(pid) is not int or pid <= 0 or port != self.port or not isinstance(start, str)
                or not start or not isinstance(build, str) or not build
                or h.get('access_mode') not in ('ReadOnly', 'SafeWrite', 'FullAccess')):
            raise SessionError('bridge_unavailable', 'Không xác minh được Bridge tại cổng đã chọn.', 503)
        if self.pid is not None and pid != self.pid:
            raise SessionError('pid_changed', 'Tiến trình CAD đã đổi. Chọn lại PID và kết nối lại MCP.')
        if self.readonly and h.get('access_mode') != 'ReadOnly':
            raise SessionError('readonly_required', 'Chọn Chỉ đọc trong AT_Khoi_Dong_Mcp_Bridge.', 403)
        return h

    def _pair(self, health):
        try:
            with self.path.open('rb') as f:
                raw = f.read(16385)
            if len(raw) > 16384:
                raise ValueError
            meta = json.loads(raw.decode('utf-8-sig'))
            if not isinstance(meta, dict):
                raise ValueError
        except (ValueError, OSError):
            raise SessionError('session_missing', 'Thiếu hoặc lỗi tệp phiên. Mở lại AT_Khoi_Dong_Mcp_Bridge.', 401) from None
        fingerprint = tuple(meta.get(k) for k in ('Pid', 'Port', 'BuildId', 'StartedUtc'))
        if (fingerprint != identity(health) or meta.get('AccessMode') != health.get('access_mode')
                or health.get('session_file_ready') is False):
            raise SessionError('stale_session', 'Tệp phiên không khớp PID/cổng/build/thời điểm/quyền.')
        token = meta.get('Token')
        if not isinstance(token, str) or not re.fullmatch('[a-fA-F0-9]{64}', token):
            raise SessionError('invalid_session', 'Khóa phiên không hợp lệ. Ghép nối lại trong CAD.', 401)
        if os.environ.get('AUTOCAD_MCP_TOKEN', '').strip() not in ('', token):
            raise SessionError('token_conflict', 'Bỏ cấu hình AUTOCAD_MCP_TOKEN tĩnh rồi khởi động lại MCP.', 401)
        with self.lock:
            if self.pid is None:
                self.pid = health['pid']
            if self.pid != health['pid']:
                raise SessionError('pid_changed', 'Không tự chuyển sang tiến trình CAD khác.')
        return token

    def _check_civil_read(self, health, action, payload, reading):
        if action in ('station_offset_convert', 'audit_subassembly_materials'):
            if not reading:
                raise SessionError('read_only', 'Không nhận tùy chọn ghi trong truy vấn kiểm tra.', 403)
            required = 'ReadOnly' if self.readonly else 'FullAccess'
            if health['access_mode'] != required:
                raise SessionError('readonly_required', 'Chế độ bộ kết nối và Bridge không khớp.', 403)
            if not isinstance(payload.get('document_name'), str) or not payload['document_name'].strip():
                raise SessionError('target_required', 'Cần document_name chính xác.', 400)
        elif not reading or action not in ('query_elevation', 'surface_elevation', 'query_surface_elevation'):
            return
        if health.get('cmdactive') != 0:
            raise SessionError('bridge_busy', 'Chỉ truy vấn khi CAD rảnh.')

    def request(self, method, endpoint, payload=None, timeout=30, is_mutation=False, *, expected=None):
        method = method.upper()
        route = endpoint.partition('?')[0]
        reading = not is_mutation and read_route(method, route, payload)
        try:
            if self.readonly and not reading:
                raise SessionError('read_only', 'Không thuộc danh sách truy vấn chỉ đọc.', 403)
            h = self.health(min(2, timeout))
            if route == '/health' and method == 'GET':
                return {'kind': 'ok', 'http_status': 200, 'data': h, 'error': None}
            if expected is not None and identity(h) != expected:
                raise SessionError('session_changed', 'Phiên đã đổi trước khi gửi yêu cầu.')
            privileged = route in ('/lisp', '/reload')
            if not reading and (h['access_mode'] == 'ReadOnly' or (privileged and h['access_mode'] != 'FullAccess')):
                raise SessionError('read_only', 'Quyền Bridge không cho phép thao tác này.', 403)
            civil = route == '/civil' and isinstance(payload, dict)
            if civil:
                self._check_civil_read(h, payload.get('action'), payload, reading)
            token = self._pair(h)
            reply = self._send(method, endpoint, payload, timeout, token)
            if reading and reply['http_status'] == 401:
                fresh = self.health(min(2, timeout))
                if identity(fresh) != identity(h):
                    raise SessionError('session_changed', 'Phiên đã đổi. Kiểm tra lại bản vẽ trước khi đọc tiếp.')
                if civil:
                    self._check_civil_read(fresh, payload.get('action'), payload, reading)
                updated = self._pair(fresh)
                if updated != token:
                    reply = self._send(method, endpoint, payload, timeout, updated)
            return reply
        except SessionError as exc:
            return exc.result()

    def handshake(self, health):
        # Phiên cũ không có /session: /status chỉ đọc, yêu cầu có DWG đang mở.
        modern = health.get('session_api') == 1
        reply = self.request('GET', '/session' if modern else '/status', timeout=2, expected=identity(health))
        data = reply.get('data') or {}
        if reply['kind'] != 'ok':
            raise SessionError(data.get('error_code', 'authentication_failed'),
                               'Chưa xác thực được phiên Bridge.', reply.get('http_status') or 503)
        n = 4 if modern else 3
        if (data.get('status') != 'connected' or identity(data)[:n] != identity(health)[:n]
                or data.get('access_mode') != health.get('access_mode')):
            raise SessionError('session_changed', 'Phản hồi xác thực không khớp phiên.')

        return data

    def verify_reload(self, previous, seconds=10, *, expected_assembly=None):
        deadline = time.monotonic() + seconds
        while time.monotonic() < deadline:
            try:
                candidate = self.health(1.5)
                if candidate['pid'] != previous['pid'] or candidate['port'] != previous['port']:
                    raise SessionError('pid_changed', 'Đã đổi tiến trình hoặc cổng.')
                if (candidate['build_id'] != previous['build_id'] and
                        candidate['started_utc'] != previous['started_utc']):
                    verified = self.handshake(candidate)
                    if expected_assembly and verified.get('assembly_name') != expected_assembly:
                        raise SessionError('wrong_assembly', 'Tên assembly không khớp DLL đã gửi.')
                    return candidate
            except SessionError as exc:
                if exc.code not in ('session_missing', 'stale_session', 'bridge_unavailable', 'session_changed'):
                    raise
            time.sleep(0.25)
        raise SessionError('reload_unverified', 'Chưa xác thực được DLL mới. Không gửi lại reload.', 504)
