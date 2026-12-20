"""Kiểm thử thuần dữ liệu. Không mở hay thao tác AutoCAD."""
import csv
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

CLI = Path(__file__).with_name('tnct.py')


class TNCT(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name)
        self.out = self.base / 'ketqua'

    def cli(self, *args, ok=True):
        p = subprocess.run([sys.executable, '-X', 'utf8', CLI, *args, '--output', self.out],
                           capture_output=True, encoding='utf8')
        self.assertEqual(p.returncode, 0 if ok else 1, p.stderr)
        if ok:
            return json.loads((self.out / 'tong_hop.json').read_text(encoding='utf8'))
        return p.stderr

    def page(self, i, name, rev=4, station=13.45):
        group = dict(alignment_name='D7', group_name='D7', handle='AE',
                     sample_line_count=2, sample_lines_page=i, sample_lines_page_size=1,
                     section_view_groups=[dict(name='S', section_view_count=1)],
                     sample_lines=[dict(name=name, station=station, number=i)])
        path = self.base / f'{i}_{rev}.json'
        path.write_text(json.dumps(dict(full_path='X.dwg', document_id='doc', revision=rev,
                                         summary={'sample_line_group_count': 1}, sample_line_groups=[group])), encoding='utf8')
        return path

    def test_pages_keep_same_station_and_no_fake_handle(self):
        report = self.cli('inspect', self.page(2, '9'), self.page(1, 'BS5'))
        self.assertEqual(report['stakes'], 2)
        self.assertIsNone(report['tables'])
        self.assertEqual(report['duplicate_stations'], 1)
        with (self.out / '04_Phieu_duyet_coc.csv').open(encoding='utf-8-sig') as f:
            rows = list(csv.DictReader(f))
        self.assertEqual(len(rows), 2)
        for row in rows:
            self.assertEqual(row['Quyết định IN-BỎ-CHỜ'], 'CHỜ')
            self.assertEqual(row['Handle cọc trong DWG đích'], '')
            self.assertEqual(row['Lý trình gốc (m)'], '')
            self.assertIn('trùng', row['Lý do'])

    def test_missing_page(self):
        self.assertIn('thiếu', self.cli('inspect', self.page(1, '1'), ok=False))
        self.assertFalse(self.out.exists())

    def test_mixed_revision(self):
        self.assertIn('phiên', self.cli('inspect', self.page(1, '1'), self.page(2, '2', 5), ok=False))

    def test_repeat_page(self):
        p = self.page(1, '1')
        self.assertIn('trang', self.cli('inspect', p, p, ok=False))

    def test_invalid_station(self):
        self.assertIn('lý trình', self.cli('inspect', self.page(1, '1', station='NaN'),
                                          self.page(2, '2'), ok=False))

    def test_preserve_previous_results(self):
        self.out.mkdir()
        self.assertIn('tồn tại', self.cli('inspect', self.page(1, '1'), self.page(2, '2'), ok=False))
        self.assertFalse(list(self.out.iterdir()))

    def test_missing_whole_group(self):
        pages = [self.page(1, '1'), self.page(2, '2')]
        for p in pages:
            data = json.loads(p.read_text(encoding='utf8'))
            data['summary'] = {'sample_line_group_count': 2}
            p.write_text(json.dumps(data), encoding='utf8')
        self.assertIn('thiếu nhóm', self.cli('inspect', *pages, ok=False))

    def test_wrong_page_header(self):
        p = self.page(1, '1')
        data = json.loads(p.read_text(encoding='utf8'))
        data['page'] = 3
        p.write_text(json.dumps(data), encoding='utf8')
        self.assertIn('trang', self.cli('inspect', p, self.page(2, '2'), ok=False))

    def test_mcp_page_with_empty_group(self):
        pages = [self.page(1, 'G1'), self.page(2, 'G2')]
        for i, p in enumerate(pages, 1):
            data = json.loads(p.read_text(encoding='utf8'))
            data['document'] = data.pop('full_path')
            data.update(page=i, page_size=1, summary={'sample_line_group_count': 2})
            data['sample_line_groups'].append(dict(data['sample_line_groups'][0],
                group_name='D7 (2)', sample_line_count=0, sample_lines=[],
                handle='AF', section_view_groups=[]))
            p.write_text(json.dumps(data), encoding='utf8')
        report = self.cli('inspect', *pages)
        self.assertEqual(len(report['groups']), 2)
        self.assertIn('nhóm rỗng', report['groups'][1]['warnings'])

    def test_reference(self):
        ref = CLI.resolve().parents[4] / 'output' / 'TNCT_ThamChieu_20261221'
        if not ref.is_dir():
            self.skipTest('Không có bộ tham chiếu cục bộ')
        r = self.cli('reference', ref)
        self.assertEqual((len(r['groups']), r['stakes'], r['tables'], r['duplicate_stations']),
                         (29, 558, 435, 2))
        group = next(g for g in r['groups'] if g['group'] == '702')
        self.assertEqual(sorted(x['count'] for x in group['qto']), [23, 23])
        self.assertEqual(len({q['materials'] for g in r['groups'] for q in g['qto']}), 7)


if __name__ == '__main__':
    unittest.main()
