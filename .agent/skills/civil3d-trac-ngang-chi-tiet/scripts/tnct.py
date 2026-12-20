"""Đọc ảnh chụp dữ liệu TNCT; không kết nối CAD và không duyệt thay kỹ sư."""
import argparse
import csv
import json
import math
import sys
from collections import Counter, defaultdict
from pathlib import Path


FIELDS = ('Tuyến,Nhóm cọc,Handle cọc trong DWG đích,Tên cọc,Lý trình gốc (m),Quyết định IN-BỎ-CHỜ,'
          'Lý do,Nguồn TN,Nguồn Top,Nguồn Datum,Corridor và baseline,Nguồn phụ,Bộ vật liệu,'
          'Số bảng dự kiến,Khung hiện hữu,Thao tác GIỮ-TẠO-KIỂM,Người duyệt,'
          'Lý trình đọc (m),Handle tham chiếu,Số cọc MCP').split(',')
CHECK = ('Tuyến,Nhóm cọc,Handle cọc trong DWG đích,Lý trình gốc (m),Nhóm khung,Số tờ,Khung,'
         'Kết quả 4 hàng,Nguồn liên kết,QTO dự kiến,QTO thực tế,Kiểm tra đơn vị,Va chạm chữ và khung,'
         'Lỗi hoặc ngoại lệ,Trạng thái,Người kiểm').split(',')


def require(condition, message):
    if not condition:
        raise ValueError(message)


def text(value):
    require(isinstance(value, str) and value.strip(), 'Thiếu tên hoặc định danh')
    return value.strip()


def station(value):
    try:
        n = float(value)
    except (TypeError, ValueError):
        raise ValueError('Thiếu lý trình số') from None
    require(not isinstance(value, bool) and math.isfinite(n), 'Sai lý trình')
    return f'{n:.3f}'


def rows(folder, filename, required):
    with (folder / filename).open(encoding='utf-8-sig', newline='') as f:
        reader = csv.DictReader(f, strict=True)
        require(set(required) <= set(reader.fieldnames or []), f'Sai tiêu đề {filename}')
        for r in reader:
            require(None not in r, f'Sai số cột {filename}:{reader.line_num}')
            yield tuple(text(r[k]) for k in required)


def reference(folder):
    groups, handles = {}, set()
    keys = ['Tuyến cha', 'Nhóm cọc']
    for file, fields in [
        ('01_Nhom_coc.csv', ['Handle nhóm', 'Số cọc', 'Số bảng QTO']),
        ('02_Coc.csv', ['Handle cọc', 'Cọc', 'Lý trình LIST (m)']),
        ('03_Bang_QTO.csv', ['Handle bảng', 'Danh sách vật liệu', 'Vật liệu theo LIST'])
    ]:
        for al, name, handle, a, b in rows(folder, file, keys + fields):
            require(handle.upper() not in handles, f'Trùng handle {handle}')
            handles.add(handle.upper())
            key = al, name
            if file.startswith('01'):
                require(key not in groups, f'Trùng nhóm {key}')
                groups[key] = dict(handle=handle, total=int(a), tables=int(b),
                                   items=[], qto=Counter(), views=None)
            elif file.startswith('02'):
                groups[key]['items'].append((station(b), a, handle, ''))
            else:
                groups[key]['qto'][a, b] += 1
    for key, g in groups.items():
        require(sum(g['qto'].values()) == g['tables'], f'Lệch số bảng {key}')
    return groups, {'reference': str(folder.resolve())}


def inspect_pages(paths):
    groups, identity, pages = {}, None, defaultdict(set)
    for path in paths:
        data = json.loads(path.read_text(encoding='utf-8-sig'))
        require(isinstance(data, dict) and data.get('status', 'success') == 'success'
                and not data.get('summary_only'), f'Cần inspect_all chi tiết: {path}')
        doc = text(data.get('document') or data.get('full_path'))
        require(data.get('full_path', doc) == doc, 'Sai đường dẫn bản vẽ')
        rev = data['revision']
        require(type(rev) is int and rev >= 0, 'Thiếu revision')
        total = data['summary']['sample_line_group_count']
        require(type(total) is int and total > 0, 'Sai tổng số nhóm')
        current = dict(document=doc, document_id=text(data['document_id']), revision=rev,
                       sample_line_group_count=total)
        require(identity is None or identity == current, 'Khác phiên, DWG hoặc revision')
        identity = current
        require(isinstance(data['sample_line_groups'], list) and data['sample_line_groups'],
                'Không thấy nhóm cọc')
        require(len(data['sample_line_groups']) == total, 'Dữ liệu thiếu nhóm hoặc thừa nhóm; đọc không lọc')
        for r in data['sample_line_groups']:
            key = text(r['alignment_name']), text(r['group_name'])
            n, page, size = (r[k] for k in ('sample_line_count', 'sample_lines_page',
                                            'sample_lines_page_size'))
            require(all(type(v) is int for v in (n, page, size)) and n >= 0 and min(page, size) > 0,
                    f'Sai phân trang {key}')
            require(data.get('page', page) == page and data.get('page_size', size) == size,
                    f'Sai tiêu đề trang {key}')
            meta = dict(handle=text(r['handle']), total=n, size=size, views=r['section_view_groups'])
            require(isinstance(meta['views'], list), 'Thiếu danh sách nhóm khung')
            g = groups.setdefault(key, dict(**meta, items=[], tables=None, qto=Counter()))
            require(all(g[k] == v for k, v in meta.items()), f'Nhóm thay đổi {key}')
            require(page not in pages[key], f'Trùng trang {key}: {page}')
            pages[key].add(page)
            items = r['sample_lines']
            expected = max(0, min(size, n - (page - 1) * size))
            require(isinstance(items, list) and len(items) == expected, f'Sai số cọc trang {page}: {key}')
            for item in items:
                g['items'].append((station(item['station']), text(item['name']), '', item['number']))
    require(len(groups) == identity['sample_line_group_count'], 'Danh sách nhóm thay đổi')
    for key, g in groups.items():
        count = max(1, (g['total'] + g['size'] - 1) // g['size'])
        require(sum(p <= count for p in pages[key]) == count, f'Nhóm {key} thiếu trang')
    require(len({g['handle'].upper() for g in groups.values()}) == len(groups), 'Trùng handle nhóm')
    return groups, identity


def prepare(groups, identity):
    require(groups, 'Thiếu nhóm cọc')
    form, summary = [], []
    parents = Counter(al for al, _ in groups)
    twins = 0
    for (al, name), g in groups.items():
        require(len(g['items']) == g['total'], f'Lệch số cọc {al}/{name}')
        freq = Counter(i[0] for i in g['items'])
        duplicates = [v for v, n in freq.items() if n > 1]
        twins += len(duplicates)
        notes = []
        if parents[al] > 1:
            notes.append('nhiều nhóm cùng tuyến')
        if al != name:
            notes.append('tên nhóm khác tuyến')
        if not g['total']:
            notes.append('nhóm rỗng')
        if len(g['qto']) > 1:
            notes.append('nhiều bộ QTO')
        if g['tables'] == 0:
            notes.append('không thấy bảng trong mẫu')
        if g['views']:
            notes.append('kiểm tra khung hiện hữu trước khi tạo')
        qto = [dict(name=k, materials=m, count=n) for (k, m), n in g['qto'].items()]
        summary.append(dict(alignment=al, group=name, handle=g['handle'], stakes=g['total'],
                            tables=g['tables'], qto=qto, view_groups=g['views'],
                            duplicate_stations=duplicates, warnings=notes))
        for km, label, ref, number in sorted(g['items'], key=lambda i: float(i[0])):
            reason = ['chỉ tham chiếu' if ref else 'cần xác minh handle, nguồn và phạm vi', *notes]
            if freq[km] > 1:
                reason.append('trùng lý trình hiển thị; kiểm tra hình học')
            form.append([al, name, '', label, '', 'CHỜ', '; '.join(reason), *([''] * 8),
                         'KIỂM', '', km, ref, number])
    tables = sum(g['tables'] for g in groups.values()) if 'reference' in identity else None
    return dict(source=identity, approved=False, stakes=len(form), tables=tables,
                duplicate_stations=twins, groups=summary), form


def cell(value):
    if isinstance(value, str) and value.lstrip().startswith(('=', '+', '-', '@')):
        return "'" + value
    return value


def write_output(folder, report, form):
    require(not folder.exists(), f'Thư mục đã tồn tại: {folder}')
    folder.mkdir(parents=True, exist_ok=False)
    for name, header, lines in [('04_Phieu_duyet_coc.csv', FIELDS, form),
                                ('05_Kiem_tra_sau_ve.csv', CHECK, [])]:
        with (folder / name).open('x', encoding='utf-8-sig', newline='') as f:
            writer = csv.writer(f)
            writer.writerow(header)
            writer.writerows([cell(v) for v in row] for row in lines)
    with (folder / 'tong_hop.json').open('x', encoding='utf8') as f:
        json.dump(report, f, indent=2, ensure_ascii=False, allow_nan=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest='mode', required=True)
    ref = commands.add_parser('reference', help='Ba CSV 01–03 của mẫu')
    ref.add_argument('folder', type=Path)
    snap = commands.add_parser('inspect', help='Các trang inspect_all đã ghim phiên')
    snap.add_argument('pages', type=Path, nargs='+')
    for command in (ref, snap):
        command.add_argument('--output', type=Path, required=True, help='Thư mục mới')
    args = parser.parse_args()
    try:
        source = reference(args.folder) if args.mode == 'reference' else inspect_pages(args.pages)
        report, form = prepare(*source)
        write_output(args.output, report, form)
    except (OSError, ValueError, TypeError, KeyError, csv.Error, OverflowError) as exc:
        print(f'Dừng, không dùng kết quả chưa hoàn chỉnh: {exc}', file=sys.stderr)
        return 1
    print(f"{len(report['groups'])} nhóm, {len(form)} cọc CHỜ. Kết quả: {args.output}")
    return 0


if __name__ == '__main__':
    sys.exit(main())
