"""Dùng cổng tạm và hồ sơ người dùng giả. Không khởi chạy AutoCAD hoặc mượn phiên thật."""
import asyncio
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import secrets
import sys
import tempfile
import threading
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'scripts' / 'mcp'))
import autocad_stdio
from check_readonly import run_smoke
from civil_session import CivilSession, SessionError, identity


class FakeBridge(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        f = self.server.fixture
        endpoint = self.path.split('?')[0]
        body = json.loads(self.rfile.read(int(self.headers.get('Content-Length', 0))) or '{}')
        f.calls.append((endpoint, body.get('action')))
        code = 200
        info = dict(f.health)
        if endpoint == '/health':
            if 'Authorization' in self.headers:
                f.leak = True
        else:
            if f.rotate:
                f.rotate = False
                f.publish()
            if self.headers.get('Authorization') != 'Bearer ' + f.secret or f.reject:
                code, info = 401, {'status': 'error', 'error_code': 'unauthorized'}
            elif f.disconnect:
                self.close_connection = True
                return
            elif endpoint == '/reload':
                code, info = 202, {'status': 'submitted'}
                f.restart()
            elif endpoint in ('/session', '/status'):
                info.update(status='connected', assembly_name='plugin', document_id='test-id', revision=10, active_document='Smoke.dwg',
                            full_path='Smoke.dwg', modelspace_entity_count=0)
            elif endpoint == '/civil' and body.get('action') == 'audit_subassembly_materials':
                f.material_request = body
                info = {'status': 'success', 'action': body['action'], 'read_only': True,
                        'build_id': f.health['build_id'], 'document_id': 'test-id', 'revision': 10,
                        'summary': {'row_count': 1, 'assigned': 0, 'missing': 1, 'unverified': 0},
                        'rows': [{'assembly': 'A', 'subassembly': 'Vỉa hè', 'shape_code': 'S1',
                                  'material': None, 'status': 'Thiếu'}]}
            elif endpoint == '/civil' and body.get('action') == 'station_offset_convert':
                f.station_request = body
                info = {'status': 'success', 'action': body['action'], 'read_only': True,
                        'civil_units': 'Meters', 'insunits': 'Meters', 'coordinate_system': 'ZONE-A'}
            elif endpoint in ('/bulk', '/civil', '/propsets'):
                info = {'status': 'success'}
            else:
                code, info = 404, {'status': 'error'}
        data = json.dumps(info).encode()
        self.send_response(code)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Content-Length', str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    do_POST = do_GET


class SessionTests(unittest.TestCase):
    def setUp(self):
        env = patch.dict(os.environ, {'AUTOCAD_MCP_TOKEN': ''})
        env.start()
        self.addCleanup(env.stop)
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.calls = []
        self.leak = self.reject = self.rotate = self.disconnect = False
        http = ThreadingHTTPServer(('127.0.0.1', 0), FakeBridge)
        http.fixture = self
        self.health = dict(port=http.server_port, pid=101, started_utc='start1', build_id='build1',
                           auth_required=True, status='ok', session_api=1, access_mode='ReadOnly', cmdactive=0)
        self.session = CivilSession(f'http://127.0.0.1:{http.server_port}', self.root / 'Civil3D_Tools_MCP')
        self.session.path.parent.mkdir()
        self.publish()
        self.addCleanup(http.server_close)
        thread = threading.Thread(target=http.serve_forever, args=(0.02,), daemon=True)
        thread.start()
        self.addCleanup(thread.join)
        self.addCleanup(http.shutdown)

    def publish(self, **override):
        self.secret = secrets.token_hex(32)
        data = dict(zip(('Pid', 'Port', 'BuildId', 'StartedUtc'), identity(self.health)))
        data.update(Token=self.secret, AccessMode=self.health['access_mode'])
        data.update(override)
        self.session.path.write_text(json.dumps(data), encoding='utf-8-sig')

    def restart(self):
        self.health.update(build_id='build2', started_utc='start2', access_mode='ReadOnly')
        self.publish()

    def test_stdio_read_only(self):
        self.session.readonly = True
        asyncio.run(run_smoke(self.session, 'Smoke.dwg'))
        self.assertFalse(self.leak)
        self.assertEqual([item for item in self.calls if item[0] not in ('/health', '/session')], [
            ('/status', None), ('/bulk', 'summary'), ('/civil', 'summary'), ('/propsets', 'list_definitions'),
            ('/civil', 'list_schedule_styles'), ('/status', None)])

    def test_material_audit_stdio(self):
        self.session.readonly = True
        asyncio.run(run_smoke(self.session, 'Smoke.dwg', materials=True))
        self.assertEqual(self.material_request['document_name'], 'Smoke.dwg')
        self.assertEqual(self.material_request['page_size'], 5)
        self.assertFalse(self.leak)
        payload = {'action': 'audit_subassembly_materials', 'rebuild': True}
        result = self.session.request('POST', '/civil', payload)
        self.assertEqual(result['http_status'], 403)
        self.assertEqual(self.calls.count(('/civil', payload['action'])), 1)

    @unittest.skipUnless(autocad_stdio.DEFAULT_SERVER.is_file(), 'Cần server Python gốc để kiểm tra stdio')
    def test_mcp_discovery_and_survey(self):
        from mcp import ClientSession, StdioServerParameters
        from mcp.client.stdio import stdio_client

        async def check(readonly):
            args = ['-B', autocad_stdio.__file__, '--pid', '101', '--server', str(autocad_stdio.DEFAULT_SERVER)]
            if readonly:
                args.append('--readonly')
            env = dict(LOCALAPPDATA=str(self.root), PYTHONUTF8='1', PYTHONIOENCODING='utf-8',
                       AUTOCAD_MCP_BRIDGE_URL=f'http://127.0.0.1:{self.session.port}',
                       AUTOCAD_MCP_CSHARP_DIR=str(autocad_stdio.ROOT), AUTOCAD_MCP_OUTPUT_DIR=str(self.root),
                       AUTOCAD_MCP_RUNTIME_DIR=str(self.root))
            stdio = StdioServerParameters(command=sys.executable, env=env, args=args)
            async with stdio_client(stdio) as streams, ClientSession(*streams) as client:
                await client.initialize()
                tools = (await client.list_tools()).tools
                self.assertEqual(len(tools), 14)
                hints = {t.name: t.annotations.model_dump(by_alias=True) for t in tools if t.annotations}
                self.assertEqual(len(hints), 14)
                reads = {name for name, hint in hints.items() if hint['readOnlyHint']}
                self.assertEqual(reads, {'autocad_status', 'autocad_inspect_drawing', 'civil3d_inspect'}
                                 if readonly else {'autocad_status', 'autocad_inspect_drawing'})
                self.assertTrue(hints['autocad_execute_lisp']['destructiveHint'])
                self.assertTrue(hints['civil3d_automate']['destructiveHint'])
                self.assertIn('preview_survey_csv', next(t.description for t in tools if t.name == 'civil3d_automate'))
                resources = {str(r.uri) for r in (await client.list_resources()).resources}
                self.assertEqual(resources, {'civil3d://status', 'civil3d://capabilities'})

                async def resource(name):
                    response = await client.read_resource('civil3d://' + name)
                    text = response.contents[0].text
                    self.assertNotIn(self.secret, text)
                    self.assertNotIn('Smoke.dwg', text)
                    return json.loads(text)

                self.calls.clear()
                self.assertEqual((await resource('capabilities'))['readonly'], readonly)
                for extra, status in [({}, 'success'), ({'dry_run': False}, 'error'),
                                      ({'action': 'create_alignment'}, 'error')]:
                    resp = await client.call_tool('civil3d_automate', {'action': 'preview_survey_csv',
                        'params': {'format': 'PNEZD', 'csv_text': '1,99,88,55,TN', **extra}})
                    data = json.loads(resp.content[0].text)
                    self.assertEqual(data['status'], status)
                    if status == 'success':
                        self.assertEqual(data['bounds_en'], [88, 99, 88, 99])
                self.assertEqual(self.calls, [])
                self.assertTrue((await resource('status'))['connected'])
                self.reject = True
                self.assertFalse((await resource('status'))['connected'])
                self.reject = False
                self.health.pop('session_api')
                self.assertFalse((await resource('status'))['connected'])
                self.health['session_api'] = 1
                self.assertEqual({p for p, _ in self.calls}, {'/session', '/health'})
                self.assertFalse(self.leak)
                audit = next(t for t in tools if t.name == 'civil3d_inspect')
                resp = await client.call_tool(audit.name, dict(action='audit_subassembly_materials',
                                              document_name='Smoke.dwg', page=1, page_size=5))
                self.assertIs(json.loads(resp.content[0].text)['read_only'], True)
                self.assertEqual(self.material_request['document_name'], 'Smoke.dwg')
                self.assertEqual(self.calls.count(('/civil', 'audit_subassembly_materials')), 1)
                tool = next(t for t in tools if t.name == 'civil3d_automate')
                self.assertIn('station_offset_convert', tool.description)
                kw = dict(action='station_offset_convert', document_name='Smoke.dwg', alignment_name='T1',
                          params=dict(stations=[10], points=[[11, 22]], expected_units='Meters',
                                      expected_coordinate_system='ZONE-A'))
                resp = await client.call_tool(tool.name, kw)
                self.assertEqual(json.loads(resp.content[0].text)['status'], 'success', resp.content[0].text)
                self.assertIs(json.loads(resp.content[0].text)['read_only'], True)
                self.assertEqual(self.station_request['alignment_name'], 'T1')
                self.assertEqual(self.station_request['document_name'], 'Smoke.dwg')
                for k, v in kw['params'].items():
                    self.assertEqual(self.station_request[k], v)
                for changes in ({'document_name': ''}, {'alignment_name': ''},
                                {'params': {'stations': [1], 'rebuild': True}},
                                {'params': {'stations': [1], 'action': 'create_alignment'}}):
                    denied = await client.call_tool(tool.name, {**kw, **changes})
                    self.assertEqual(json.loads(denied.content[0].text)['status'], 'error')
                self.assertEqual(self.calls.count(('/civil', 'station_offset_convert')), 1)
                self.assertFalse(self.leak)

        for readonly in (True, False):
            self.health['access_mode'] = 'ReadOnly' if readonly else 'FullAccess'
            self.publish()
            asyncio.run(check(readonly))

    def test_specialized_reads_require_matching_mode_idle_and_no_writes(self):
        for action in ('station_offset_convert', 'audit_subassembly_materials'):
            with self.subTest(action=action):
                payload = dict(action=action, document_name='Smoke.dwg')
                if action == 'station_offset_convert':
                    payload.update(stations=[10], alignment_name='T1')
                def query(**extra):
                    return self.session.request('POST', '/civil', {**payload, **extra})['data']
                self.health.update(access_mode='SafeWrite', cmdactive=0)
                self.publish()
                self.assertEqual(query()['error_code'], 'readonly_required')
                self.health.update(access_mode='FullAccess', cmdactive=1)
                self.publish()
                self.assertEqual(query()['error_code'], 'bridge_busy')
                self.health.update(cmdactive=0)
                self.assertEqual(query(rebuild=True)['error_code'], 'read_only')
                self.assertEqual(query(document_name='')['error_code'], 'target_required')
                self.session.readonly = True
                self.assertEqual(query()['error_code'], 'readonly_required')
                self.session.readonly = False
                self.assertNotIn(('/civil', action), self.calls)
                self.assertIs(query()['read_only'], True)
                self.assertEqual(self.calls.count(('/civil', action)), 1)

    def test_station_requires_matching_mode_and_idle(self):
        args = dict(document_name='Smoke.dwg', alignment_name='T1', params={'stations': [10]})
        def convert():
            return autocad_stdio.convert_stations(self.session, **args)
        self.assertEqual(convert()['error_code'], 'readonly_required')
        self.session.readonly = True
        self.health['cmdactive'] = 1
        self.assertEqual(convert()['error_code'], 'bridge_busy')
        self.assertNotIn(('/civil', 'station_offset_convert'), self.calls)
        self.health.update(cmdactive=0, access_mode='FullAccess')
        self.assertEqual(convert()['error_code'], 'readonly_required')

    def test_legacy_handshake(self):
        del self.health['session_api']
        self.session.handshake(self.health)
        self.assertIn(('/status', None), self.calls)

    def test_missing_invalid_stale(self):
        self.session.path.unlink()
        self.assertEqual(self.session.request('GET', '/status')['data']['error_code'], 'session_missing')
        self.session.path.write_text('{')
        self.assertEqual(self.session.request('GET', '/status')['data']['error_code'], 'session_missing')
        for key in ('Port', 'Pid', 'StartedUtc', 'BuildId', 'AccessMode', 'Token'):
            self.publish(**{key: 'other'})
            self.assertTrue(self.session.request('GET', '/status')['data']['nothing_ran'])
        self.assertEqual({k for k, _ in self.calls}, {'/health'})

    def test_read_retry_on_rotation_only(self):
        self.rotate = True
        result = self.session.request('GET', '/status')
        self.assertEqual('ok', result['kind'])
        self.assertNotIn(self.secret, str(result))
        self.assertEqual(self.calls.count(('/status', None)), 2)
        self.reject = True
        self.assertEqual(401, self.session.request('GET', '/status')['http_status'])
        self.assertEqual(self.calls.count(('/status', None)), 3)

    def test_mutation_not_replayed(self):
        self.health.update(access_mode='FullAccess')
        self.publish()
        self.rotate = True
        reply = self.session.request('POST', '/civil', {'action': 'create_profile'}, is_mutation=True)
        self.assertEqual(reply['http_status'], 401)
        self.assertEqual(self.calls.count(('/civil', 'create_profile')), 1)

    def test_disconnect_no_replay(self):
        self.health.update(access_mode='FullAccess')
        self.publish()
        self.disconnect = True
        reply = self.session.request('POST', '/reload', {}, is_mutation=True)
        self.assertEqual(reply['kind'], 'timeout_unknown')
        self.assertEqual(self.calls.count(('/reload', None)), 1)

    def test_skips_mutation_after_reload_during_build(self):
        self.health.update(access_mode='FullAccess')
        self.publish()
        before = identity(self.health)
        self.restart()
        reply = self.session.request('POST', '/reload', {}, is_mutation=True, expected=before)
        self.assertEqual(reply['data']['error_code'], 'session_changed')
        self.assertNotIn(('/reload', None), self.calls)

    def test_no_static_token_fallback(self):
        with patch.dict(os.environ, {'AUTOCAD_MCP_TOKEN': secrets.token_hex(32)}):
            self.assertEqual(self.session.request('GET', '/status')['data']['error_code'], 'token_conflict')
        self.assertNotIn(('/status', None), self.calls)

    def test_never_switch_pid(self):
        self.session.handshake(self.health)
        self.health.update(pid=202)
        self.publish()
        self.assertEqual(self.session.request('GET', '/status')['data']['error_code'], 'pid_changed')

    def test_unverified_reloads(self):
        original = self.health.copy()
        self.health.update(build_id='build2')
        self.publish()
        with self.assertRaisesRegex(SessionError, 'DLL'):
            self.session.verify_reload(original, seconds=0.1)
        self.restart()
        self.reject = True
        with self.assertRaises(SessionError):
            self.session.verify_reload(original, seconds=1)
        self.assertFalse(self.leak)

    def test_reject_wrong_assembly(self):
        before = self.health.copy()
        self.restart()
        with self.assertRaises(SessionError) as caught:
            self.session.verify_reload(before, expected_assembly='different')
        self.assertEqual('wrong_assembly', caught.exception.code)

    def test_verified_reload(self):
        self.health.update(access_mode='FullAccess')
        self.publish()
        dll = self.root / 'plugin.dll'
        dll.touch()
        def write_marker(*args, **kwargs):
            (self.root / 'last_dll.txt').write_text(str(dll), encoding='utf-8')
            return autocad_stdio.subprocess.CompletedProcess([], 0)
        with patch.object(autocad_stdio, 'ROOT', self.root), patch('subprocess.run') as build:
            build.side_effect = write_marker
            result = autocad_stdio.reload_plugin(self.session, None)
            self.assertTrue(result.get('verified'))
            self.assertEqual(result['access_mode'], 'ReadOnly')
            self.assertEqual(self.calls.count(('/reload', None)), 1)
            self.assertEqual(self.calls.count(('/session', None)), 2)
            self.assertEqual(autocad_stdio.reload_plugin(self.session, 'TEST')['error_code'], 'post_command_disabled')
            self.assertEqual(autocad_stdio.reload_plugin(self.session, None)['error_code'], 'reload_forbidden')
            self.assertEqual(build.call_count, 1)

    def test_readonly_blocks_writes_and_nonlocal(self):
        with self.assertRaises(ValueError):
            CivilSession('http://example.invalid:18888', self.root)
        self.session.readonly = True
        for path, body in [('/lisp', {}), ('/reload', {}), ('/manage', {'action': 'zoom_extents'}),
                           ('/civil', {'action': 'check_surfaces', 'rebuild': True}),
                           ('/bulk', {'action': 'modify_where'})]:
            self.assertEqual(403, self.session.request('POST', path, body)['http_status'])
        self.assertEqual(self.calls, [])
        self.health.update(access_mode='FullAccess')
        self.assertEqual(403, self.session.request('GET', '/status')['http_status'])
        self.assertEqual(self.calls, [('/health', None)])


if __name__ == '__main__':
    unittest.main(verbosity=2)
