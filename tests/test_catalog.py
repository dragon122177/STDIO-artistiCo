import tempfile, unittest
from pathlib import Path
from catalog import refresh
class CatalogTests(unittest.TestCase):
    def test_delta(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)/"assets";folder=root/"ab";folder.mkdir(parents=True)
            store=Path(d)/"catalog";a=folder/"abcdef12";b=folder/"abcdef13"
            a.write_bytes(b"UnityFS\0first")
            _,first=refresh(root,store)
            self.assertTrue(first["baseline"])
            a.write_bytes(b"UnityFS\0changed");b.write_bytes(b"UnityFS\0new")
            _,delta=refresh(root,store,True)
            self.assertEqual(delta["new"],["abcdef13"])
            self.assertEqual(delta["changed"],["abcdef12"])
            a.unlink()
            _,delta=refresh(root,store)
            self.assertEqual(delta["missing"],["abcdef12"])
            self.assertEqual(b.read_bytes(),b"UnityFS\0new")
    def test_empty(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d)
            with self.assertRaises(ValueError):refresh(root,root/"catalog")
            with self.assertRaises(ValueError):refresh(root,root.parent/"test-catalog")
