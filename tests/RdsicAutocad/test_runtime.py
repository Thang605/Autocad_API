"""Kiểm tra MCP cục bộ, không nạp backend, COM hoặc bản vẽ."""
import asyncio
import json
import os
from pathlib import Path
import sys
import unittest

from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client

ROOT = Path(__file__).resolve().parents[2]
LAUNCHER = ROOT / 'scripts/mcp/rdsic_autocad.py'
ORIGINAL = {'annotation', 'block', 'drawing', 'entity', 'layer', 'pid', 'system', 'view'}


async def inspect_tools(test):
    # So sánh với máy chủ chính chủ bằng cùng một Python, không thực thi lệnh từ JSON.
    env = {'AUTOCAD_MCP_BACKEND': 'file_ipc', 'AUTOCAD_MCP_AUTO_BOOTSTRAP': '0',
           'AUTOCAD_MCP_AUTOLOAD': '0'}
    base = ['-I', '-B', '-X', 'utf8']
    for target in (['-m', 'autocad_mcp'], [str(LAUNCHER)]):
        params = StdioServerParameters(command=sys.executable, args=base + target, env=env)
        with open(os.devnull, 'w') as err:
            async with stdio_client(params, errlog=err) as streams, ClientSession(*streams) as session:
                test.assertEqual((await session.initialize()).serverInfo.name, 'autocad-mcp')
                tools = {t.name: t for t in (await session.list_tools()).tools}
                if target[0] == '-m':
                    test.assertEqual(set(tools), ORIGINAL)
                    vendor = tools
                    continue
                test.assertEqual(set(tools), ORIGINAL | {'rdsic_runtime'})
                for name in ORIGINAL:
                    test.assertEqual(tools[name].inputSchema, vendor[name].inputSchema)
                test.assertTrue(tools['rdsic_runtime'].annotations.readOnlyHint)
                test.assertFalse(tools['rdsic_runtime'].inputSchema.get('properties'))
                direct = await session.call_tool('system', {'operation': 'runtime'})
                report = await session.call_tool('rdsic_runtime', {})
                test.assertFalse(direct.isError or report.isError)
                raw = json.loads(direct.content[0].text)
                brief = json.loads(report.content[0].text)
                test.assertEqual(brief, {
                    'runtime_ok': True, 'version': '3.2.0', 'backend_env': 'file_ipc',
                    'build_match': raw['loaded_build'] == raw['disk_build'],
                    'qualification': raw['native_qualification']['state'], 'cad_checked': False,
                })
                test.assertTrue(brief['build_match'])
                test.assertEqual(Path(raw['module']).resolve(),
                                 (Path(sys.prefix).parent / 'src/autocad_mcp/server.py').resolve())


class RuntimeTest(unittest.TestCase):
    def test_tools(self):
        self.assertTrue(LAUNCHER.is_file(), 'Chưa có bộ khởi chạy chẩn đoán RDSIC')
        asyncio.run(asyncio.wait_for(inspect_tools(self), timeout=30))


if __name__ == '__main__':
    unittest.main()
