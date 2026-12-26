"""Kiểm tra điểm khảo sát trong bộ nhớ. Không mở tệp, không gọi Bridge."""
import csv
import io
import math
import re

MAX_POINTS = 5000
MAX_CHARS = 500_000
FORMATS = ('PENZD', 'PNEZD')
NUMBER = re.compile(r'[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[Ee][+-]?[0-9]+)?')


def _error(code, line=None):
    result = {'status': 'error', 'error_code': code, 'nothing_ran': True}
    if line is not None:
        result['line'] = line
    return result


def _valid_bounds(box):
    if not isinstance(box, list) or len(box) != 4:
        return False
    try:
        return (all(type(n) in (int, float) and math.isfinite(n) for n in box)
                and box[0] <= box[2] and box[1] <= box[3])
    except OverflowError:
        return False


def _inside(box, e, n):
    return box[0] <= e <= box[2] and box[1] <= n <= box[3]


def preview_survey(params):
    if not isinstance(params, dict) or params.keys() - {'format', 'csv_text', 'expected_bounds'}:
        return _error('invalid_params')
    order, text, box = params.get('format'), params.get('csv_text'), params.get('expected_bounds')
    if order not in FORMATS:
        return _error('invalid_format')
    if not isinstance(text, str):
        return _error('invalid_csv')
    if len(text) > MAX_CHARS:
        return _error('csv_too_large')
    if 'expected_bounds' in params and not _valid_bounds(box):
        return _error('invalid_bounds')

    rows = csv.reader(io.StringIO(text.removeprefix('\ufeff'), newline=''), strict=True)
    ids = set()
    min_e = min_n = min_z = math.inf
    max_e = max_n = max_z = -math.inf
    try:
        for row in rows:
            if not row or (len(row) == 1 and not row[0].strip()):
                continue
            if len(ids) >= MAX_POINTS:
                return _error('too_many_points', rows.line_num)
            if len(row) != 5:
                return _error('invalid_row', rows.line_num)
            point = row[0].strip()
            if not re.fullmatch(r'[0-9]{1,10}', point) or not 1 <= int(point) <= 4294967295:
                return _error('invalid_point', rows.line_num)
            if int(point) in ids:
                return _error('duplicate_point', rows.line_num)
            ids.add(int(point))
            values = [col.strip() for col in row[1:4]]
            if not all(NUMBER.fullmatch(col) for col in values):
                return _error('invalid_coordinate', rows.line_num)
            e, n, z = map(float, values)
            if not all(map(math.isfinite, (e, n, z))):
                return _error('invalid_coordinate', rows.line_num)
            if order == 'PNEZD':
                e, n = n, e
            if box and not _inside(box, e, n):
                code = 'possible_en_swap' if _inside(box, n, e) else 'outside_bounds'
                return _error(code, rows.line_num)
            min_e, min_n, min_z = min(e, min_e), min(n, min_n), min(z, min_z)
            max_e, max_n, max_z = max(e, max_e), max(n, max_n), max(z, max_z)
    except csv.Error:
        return _error('invalid_csv', rows.line_num)
    if not ids:
        return _error('empty_csv')
    return {'status': 'success', 'dry_run': True, 'drawing_checked': False, 'format': order,
            'point_count': len(ids), 'bounds_checked': box is not None,
            'bounds_en': [min_e, min_n, max_e, max_n], 'elevation_range': [min_z, max_z]}
