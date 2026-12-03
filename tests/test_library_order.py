import unittest
from core.catalog.library_order import ordered_rows

class LibraryOrderTests(unittest.TestCase):
    def test_numeric_and_name_order(self):
        rows=[{"name":"Zulu","id":"2"},{"name":"alpha","id":"100"},{"name":"Beta","id":"11"},{"name":"Alpha","id":"9"}]
        for mode,want in (("sort_name_asc",["9","100","11","2"]),("sort_name_desc",["2","11","9","100"]),
                          ("sort_id_asc",["2","9","11","100"]),("sort_id_desc",["100","11","9","2"])):
            self.assertEqual([r["id"] for r in ordered_rows(rows,mode)],want)
        self.assertEqual([r["id"] for r in rows],["2","100","11","9"])

    def test_mixed_package_ids_and_stable_ties(self):
        rows=[{"name":"A","id":"abc","bundle":"b"},{"name":"A","id":"9","bundle":"b"},{"name":"A","id":"9","bundle":"a"}]
        self.assertEqual([r["bundle"] for r in ordered_rows(rows,"sort_id_asc")],["a","b","b"])
        self.assertEqual(ordered_rows(rows,"sort_id_desc")[0]["id"],"abc")
        with self.assertRaises(ValueError):ordered_rows(rows,"unknown")

    def test_order_before_page_slice(self):
        rows=[{"name":str(i),"id":str(i)} for i in range(100,0,-1)]
        result=ordered_rows(rows,"sort_id_asc")
        self.assertEqual([int(r["id"]) for r in result[48:96]],list(range(49,97)))
