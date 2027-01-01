"""RDSIC Civil 3D V2: quan sát MCP qua stdio riêng, không gửi lệnh vào DWG."""
import asyncio
from datetime import datetime
from importlib import metadata, util
import json
import logging
import math
import os
from pathlib import Path
import re
import sys


# Chỉ áp dụng cho máy chủ con; không sửa biến máy, cấu hình hoặc phiên đang mở.
CHILD_ENV = {
    'AUTOCAD_MCP_BACKEND': 'file_ipc',
    'AUTOCAD_MCP_AUTO_BOOTSTRAP': '0',
    'AUTOCAD_MCP_AUTOLOAD': '0',
    'AUTOCAD_MCP_DEBUG_DETECT_FILE': '',
}
QUALIFICATIONS = ('qualified', 'different_build', 'unqualified')
WORKERS = ('absent', 'idle', 'starting', 'running', 'busy', 'stopping', 'stopped', 'error')


def new_report():
    return dict(source='independent_stdio', checked_at=datetime.now().astimezone().isoformat(timespec='seconds'),
                stage='environment', outcome='blocked', error=None, server_version=None,
                tools=None, runtime_ok=None, backend_env=None, build_match=None, qualification=None,
                backend=None, worker=None, heartbeat_age_s=None, idle_recent=None,
                pending=None, handoff=None)


def block(report, code):
    report.update(outcome='blocked', error=code)


def error_code(message):
    # Không xuất thông báo thô: có thể có mã phiên, đường dẫn hoặc dữ liệu bản vẽ.
    for marker in ('DESKTOP_BUSY_OTHER_CLIENT', 'NATIVE_BACKEND_REQUIRED'):
        if marker in message:
            return marker
    if 'no AutoCAD window found' in message:
        return 'no_cad_window'
    if 'operation' in message and 'Field required' in message:
        return 'missing_operation'
    return 'tool_error'


def decode(reply, report):
    if len(reply.content) != 1 or reply.content[0].type != 'text':
        return block(report, 'invalid_reply')
    text = reply.content[0].text
    if reply.isError:
        return block(report, error_code(text))
    try:
        result = json.loads(text)
    except ValueError:
        return block(report, 'invalid_json')
    if not isinstance(result, dict) or result.get('ok') is not True:
        return block(report, error_code(text))
    return result


def summarize_queue(payload, report):
    if not isinstance(payload, dict) or payload.get('input_transport') != 'native_queue_worker':
        return block(report, 'transport_unverified')
    report['backend'] = 'file_ipc'
    ipc, worker = payload.get('ipc'), payload.get('worker')
    # Trường thiếu khác với giá trị null; ngay cả đối tượng rỗng vẫn là bản ghi.
    if isinstance(ipc, dict) and 'pending' in ipc:
        report['pending'] = ipc['pending'] is not None
    if 'handoff' in payload:
        report['handoff'] = payload['handoff'] is not None
    if isinstance(worker, dict):
        state, age = worker.get('state'), worker.get('heartbeat_age_s')
        if state in WORKERS:
            report['worker'] = state
        if type(age) in (int, float) and age >= 0 and math.isfinite(age):
            report['heartbeat_age_s'] = age
            report['idle_recent'] = state == 'idle' and age <= 2
    if any(report[k] is None for k in ('worker', 'pending', 'handoff', 'qualification')):
        return block(report, 'incomplete_observation')
    warning = (report['pending'] or report['handoff'] or not report['idle_recent']
               or report['qualification'] != 'qualified')
    report.update(stage='done', outcome='warning' if warning else 'observed')


async def inspect_session(session, report):
    """Chỉ hai lời gọi cố định, mỗi lời gọi nhiều nhất một lần."""
    try:
        report['stage'] = 'initialize'
        info = await session.initialize()
        if info.serverInfo.name != 'autocad-mcp':
            return block(report, 'unexpected_server')
        report['stage'] = 'schema'
        tools = (await session.list_tools()).tools
        report['tools'] = len(tools)
        schemas = [t.inputSchema for t in tools if t.name == 'system']
        if len(schemas) != 1:
            return block(report, 'system_unavailable')
        schema = schemas[0]
        props = schema.get('properties', {})
        if (schema.get('required') != ['operation'] or 'data' not in props
                or props.get('operation', {}).get('type') != 'string'):
            return block(report, 'unsupported_schema')

        report['stage'] = 'runtime'
        rt = decode(await session.call_tool('system', {'operation': 'runtime'}), report)
        if rt is None:
            return
        report['runtime_ok'] = True
        if rt.get('backend_env') != 'file_ipc' or rt.get('native_transport_build') != 'queue-worker-v1':
            return block(report, 'unexpected_runtime')
        report['backend_env'] = 'file_ipc'
        qual = rt.get('native_qualification')
        if isinstance(qual, dict) and qual.get('state') in QUALIFICATIONS:
            report['qualification'] = qual['state']
        loaded = rt.get('loaded_build')
        if not isinstance(loaded, str) or not re.fullmatch('[0-9a-fA-F]{64}', loaded) or not rt.get('disk_build'):
            return block(report, 'build_unknown')
        report['build_match'] = loaded == rt['disk_build']
        if not report['build_match']:
            return block(report, 'loaded_disk_mismatch')

        report['stage'] = 'observe'
        result = decode(await session.call_tool('system', {'operation': 'worker', 'data': {'action': 'observe'}}), report)
        if result is not None:
            summarize_queue(result.get('payload'), report)
    except TimeoutError:
        block(report, 'timeout')
    except Exception:
        block(report, 'protocol_error')


async def run(report):
    # Chỉ dùng môi trường RDSIC đã cài. Không đọc hoặc thực thi lệnh từ cấu hình khác.
    venv = Path(sys.prefix)
    package = venv.parent / 'src' / 'autocad_mcp'
    module = util.find_spec('autocad_mcp')
    if (sys.platform != 'win32' or not sys.flags.isolated or venv.name != '.venv'
            or not module or not module.origin or Path(module.origin).resolve() != (package / '__init__.py').resolve()
            or not (package / 'auto_bootstrap.py').is_file()):
        return block(report, 'unexpected_environment')
    if metadata.version('autocad-mcp') != '3.2.0':
        return block(report, 'unsupported_version')
    report['server_version'] = '3.2.0'
    from mcp import ClientSession, StdioServerParameters
    from mcp.client.stdio import stdio_client

    report['stage'] = 'stdio'
    params = StdioServerParameters(command=sys.executable, args=['-I', '-B', '-X', 'utf8', '-m', 'autocad_mcp'],
                                   env=CHILD_ENV, cwd=str(venv.parent))
    with open(os.devnull, 'w') as sink:
        async with stdio_client(params, errlog=sink) as (reader, writer):
            async with ClientSession(reader, writer) as session:
                await inspect_session(session, report)


def main():
    logging.disable(logging.CRITICAL)
    report = new_report()
    try:
        if len(sys.argv) != 1:
            block(report, 'unexpected_arguments')
        else:
            asyncio.run(asyncio.wait_for(run(report), timeout=25))
    except TimeoutError:
        block(report, 'timeout')
    except (ImportError, metadata.PackageNotFoundError):
        block(report, 'missing_dependency')
    except Exception:
        block(report, 'stdio_error')
    print(json.dumps(report, allow_nan=False))
    return {'observed': 0, 'warning': 1, 'blocked': 2}[report['outcome']]


if __name__ == '__main__':
    sys.exit(main())
