"""Kiểm thử ngoại tuyến cho skill RDSIC; không tạo máy chủ hay phiên CAD."""
import asyncio
import importlib.util
import json
from pathlib import Path
from types import SimpleNamespace as NS
import unittest
from unittest.mock import AsyncMock

SCRIPT = (Path(__file__).resolve().parents[2] / '.agents/skills/rdsic-civil3d-status'
          / 'scripts/check_status.py')
spec = importlib.util.spec_from_file_location('check_status', SCRIPT)
if not SCRIPT.is_file():
    raise FileNotFoundError(SCRIPT)
probe = importlib.util.module_from_spec(spec)
spec.loader.exec_module(probe)


def reply(data, error=False):
    return NS(isError=error, content=[NS(type='text', text=json.dumps(data))])


class CheckStatus(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        self.runtime = dict(ok=True, backend_env='file_ipc', loaded_build='a'*64,
                            disk_build='a'*64, native_transport_build='queue-worker-v1',
                            native_qualification={'state':'qualified'}, cwd='PRIVATE')
        self.payload = dict(input_transport='native_queue_worker', handoff=None,
                            worker=dict(state='idle', heartbeat_age_s=2, session='PRIVATE'),
                            ipc=dict(pending=None, receipt='PRIVATE'))
        self.schema = dict(required=['operation'], properties={'operation':{'type':'string'},'data':{}})
        self.session = NS(initialize=AsyncMock(return_value=NS(serverInfo=NS(name='autocad-mcp'))),
                          list_tools=AsyncMock(return_value=NS(tools=[NS(name='system', inputSchema=self.schema)])),
                          call_tool=AsyncMock())

    async def run_probe(self, answers=None):
        self.session.call_tool.reset_mock()
        self.session.call_tool.side_effect = answers or [reply(self.runtime), reply(dict(ok=True,payload=self.payload))]
        result = probe.new_report()
        await probe.inspect_session(self.session, result)
        self.assertNotIn('PRIVATE', json.dumps(result))
        return result

    async def test_exact_calls_once_and_recent_heartbeat(self):
        r = await self.run_probe()
        self.assertEqual([a.args for a in self.session.call_tool.await_args_list], [
            ('system',{'operation':'runtime'}),('system',{'operation':'worker','data':{'action':'observe'}})])
        self.assertTrue(r['idle_recent']); self.assertFalse(r['pending']); self.assertFalse(r['handoff'])
        self.assertEqual(r['source'], 'independent_stdio'); self.assertEqual(r['backend'], 'file_ipc')
        self.assertEqual(r['outcome'],'observed'); self.assertNotIn('connected', r)

    async def test_pending_and_absent_preserved_even_with_receipt(self):
        self.runtime['native_qualification']['state']='different_build'
        self.payload.update(worker={'state':'absent'},handoff={'secret':'PRIVATE'})
        self.payload['ipc']['pending']={}
        r = await self.run_probe()
        self.assertEqual(r['qualification'],'different_build'); self.assertEqual(r['worker'],'absent')
        self.assertTrue(r['pending']); self.assertTrue(r['handoff']); self.assertEqual(r['outcome'],'warning')
        self.assertEqual(self.session.call_tool.await_count,2)

    async def test_missing_fields_are_not_empty_queue(self):
        self.payload.pop('handoff'); self.payload['ipc'].pop('pending')
        r = await self.run_probe()
        self.assertIsNone(r['pending']); self.assertIsNone(r['handoff']); self.assertNotEqual(r['outcome'],'observed')

    async def test_idle_must_be_fresh(self):
        for age in [None, True, -0.1, 2.01, '1', float('nan')]:
            self.payload['worker']['heartbeat_age_s']=age
            r = await self.run_probe()
            self.assertIsNot(r['idle_recent'], True); self.assertNotEqual(r['outcome'],'observed')

    async def test_mismatch_stops_before_observe(self):
        for bad in [dict(backend_env='auto'),dict(backend_env='ezdxf'),dict(ok=False),
                    dict(loaded_build='',disk_build=''),dict(disk_build='b'*64),dict(native_transport_build='other')]:
            r = await self.run_probe([reply({**self.runtime, **bad})])
            self.assertEqual(self.session.call_tool.await_count,1); self.assertEqual(r['outcome'],'blocked')
            self.assertIsNone(r['pending'])

    async def test_missing_parameter_does_not_retry(self):
        r=await self.run_probe([reply('operation Field required PRIVATE',True)])
        self.assertEqual(r['outcome'],'blocked'); self.assertEqual(self.session.call_tool.await_count,1)

    async def test_no_calls_on_bad_schema(self):
        self.schema['required']=[]
        r=await self.run_probe()
        self.session.call_tool.assert_not_called(); self.assertEqual(r['outcome'],'blocked')

    async def test_no_alternative_backend_or_retry(self):
        for msg in ['DESKTOP_BUSY_OTHER_CLIENT','NATIVE_BACKEND_REQUIRED','PRIVATE']:
            r=await self.run_probe([reply(self.runtime),reply(dict(ok=False,error=msg))])
            self.assertEqual(r['outcome'],'blocked'); self.assertIsNone(r['pending'])
            self.assertEqual(self.session.call_tool.await_count,2)

    async def test_timeout_stops_without_replay(self):
        r=await self.run_probe([reply(self.runtime),asyncio.TimeoutError('PRIVATE')])
        self.assertEqual(r['error'],'timeout'); self.assertIsNone(r['worker'])
        self.assertEqual(self.session.call_tool.await_count,2)

    async def test_malformed_result_sanitized(self):
        for text in ['PRIVATE', '[]', 'null']:
            r=await self.run_probe([NS(isError=False,content=[NS(type='text',text=text)])])
            self.assertEqual(r['outcome'],'blocked'); self.assertEqual(self.session.call_tool.await_count,1)

    async def test_only_known_states_pass(self):
        self.payload['worker']['state']='PRIVATE'; self.runtime['native_qualification']['state']='PRIVATE'
        r=await self.run_probe(); self.assertNotEqual(r['outcome'],'observed')

    def test_subprocess_safety(self):
        env=probe.CHILD_ENV
        self.assertEqual(env['AUTOCAD_MCP_AUTO_BOOTSTRAP'],'0'); self.assertEqual(env['AUTOCAD_MCP_AUTOLOAD'],'0')
        self.assertEqual(env['AUTOCAD_MCP_BACKEND'],'file_ipc'); self.assertEqual(env['AUTOCAD_MCP_DEBUG_DETECT_FILE'],'')


if __name__=='__main__':
    unittest.main()
