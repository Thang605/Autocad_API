"""Khởi chạy RDSIC AutoCAD của dự án và bổ sung chẩn đoán chỉ đọc cho Antigravity."""
import json
from pathlib import Path
import sys

from autocad_mcp import server


@server.mcp.tool(annotations={'readOnlyHint': True, 'destructiveHint': False,
                              'idempotentHint': True, 'openWorldHint': False},
                 structured_output=False)
async def rdsic_runtime() -> str:
    """Kiểm tra máy chủ RDSIC AutoCAD không cần tham số. Không kết nối CAD hoặc đọc DWG."""
    # Chỉ runtime: status, health và get_backend có thể khởi động worker trên bản vẽ.
    raw = json.loads(await server.system(operation='runtime'))
    expected = Path(sys.prefix).parent / 'src/autocad_mcp/server.py'
    if (raw.get('ok') is not True or Path(raw['module']).resolve() != expected.resolve()
            or Path(raw['python']).resolve() != Path(sys.executable).resolve()):
        raise RuntimeError('Không xác minh được môi trường RDSIC AutoCAD')
    loaded = raw.get('loaded_build')
    return json.dumps({
        'runtime_ok': True,
        'version': server.__version__,
        'backend_env': raw.get('backend_env'),
        'build_match': bool(loaded) and loaded == raw.get('disk_build'),
        'qualification': raw.get('native_qualification', {}).get('state'),
        'cad_checked': False,
    })


if __name__ == '__main__':
    if Path(sys.prefix).parent.name.lower() != 'autocad' or not sys.flags.isolated:
        raise SystemExit('Cần chạy bằng Python -I của RDSIC AutoCAD, không dùng bản Civil 3D.')
    server.main()
