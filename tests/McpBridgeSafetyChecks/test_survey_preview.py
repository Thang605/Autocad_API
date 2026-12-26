"""Dữ liệu tổng hợp. Không đọc đường dẫn hoặc chạm CAD."""
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'scripts' / 'mcp'))
from survey_preview import preview_survey


class SurveyTests(unittest.TestCase):
    def preview(self, text, **options):
        return preview_survey({'format': 'PENZD', 'csv_text': text, **options})

    def test_explicit_order_and_quoted_description(self):
        points = '\ufeff1,510000,1800000,2.10,"Mép, trái"\r\n2,510001,1800020,-1.5,TN\n'
        result = self.preview(points, expected_bounds=[510000, 1800000, 510001, 1800020])
        self.assertEqual(result['point_count'], 2)
        self.assertEqual(result['bounds_en'], [510000, 1800000, 510001, 1800020])
        self.assertEqual(result['elevation_range'], [-1.5, 2.1])
        self.assertNotIn('trái', str(result))
        self.assertTrue(result['dry_run'])
        self.assertFalse(result['drawing_checked'])
        self.assertEqual(self.preview('1,1800000,510000,2.1,TN', format='PNEZD')['bounds_en'],
                         [510000, 1800000, 510000, 1800000])

    def test_swap_is_reported_not_fixed(self):
        result = self.preview('1,1800000,510000,3,TN', expected_bounds=[500000, 1750000, 520000, 1850000])
        self.assertEqual(result['error_code'], 'possible_en_swap')
        self.assertNotIn('bounds_en', result)
        self.assertEqual(self.preview('1,5,6,10,A', expected_bounds=[1, 2, 3, 4])['error_code'], 'outside_bounds')

    def test_bad_data(self):
        for text, error in [('', 'empty_csv'), ('\n  \n', 'empty_csv'), ('1,2,3,4', 'invalid_row'),
                            ('1,2,3,4,"TN', 'invalid_csv'), ('1,2,NaN,4,TN', 'invalid_coordinate'),
                            ('1,1e999,3,4,TN', 'invalid_coordinate'), ('1,2,3,1_0,TN', 'invalid_coordinate'),
                            ('01,2,3,4,TN\n1,5,6,7,TC', 'duplicate_point'), ('0,2,3,4,TN', 'invalid_point'),
                            ('2' * 5000 + ',2,3,4,TN', 'invalid_point')]:
            with self.subTest(error=error):
                result = self.preview(text)
                self.assertEqual(result['error_code'], error)
                self.assertTrue(result['nothing_ran'])
        self.assertEqual(self.preview('1,2,3,4,TN\n1,3,4,5,TC')['line'], 2)

    def test_contract(self):
        for options in ({'format': 'NEZ'}, {'dry_run': False}, {'action': 'apply_cogo_csv'},
                        {'input_csv_path': 'test.csv'}, {'expected_bounds': [0, True, 3, 4]},
                        {'expected_bounds': [4, 3, 2, 1]}, {'expected_bounds': [0, 0, 1, 10**400]},
                        {'expected_bounds': [0, 0, 3, float('inf')]}, {'csv_text': None}):
            with self.subTest(fields=list(options)):
                self.assertEqual(self.preview('1,2,3,4,TN', **options)['status'], 'error')
        for params in (None, {}, {'csv_text': '1,2,3,4,TN'}):
            self.assertEqual(preview_survey(params)['status'], 'error')
        self.assertEqual(self.preview('a' * 500001)['error_code'], 'csv_too_large')
        self.assertEqual(self.preview(''.join(f'{i},2,3,4,A\n' for i in range(1, 5002)))['error_code'], 'too_many_points')


if __name__ == '__main__':
    unittest.main()
