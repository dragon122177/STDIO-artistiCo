import unittest,tempfile,zipfile
from pathlib import Path
from core.transactions.resource_transaction import apply_zip,apply_prepared,restore,sha
from core.transactions.restore_selection import plan,execute
from core.catalog.library_tracking import modification_index

class RestoreSelectionTests(unittest.TestCase):
    def fixture(self,d):
        base=Path(d);root=base/"game"/"LocalData"/"p"/"0000";store=base/"backups"
        for ref in ("ab123456","cd123456","22817d01"):
            p=root/ref[:2]/ref;p.parent.mkdir(parents=True);p.write_bytes(b"UnityFS\0old")
        return base,root,store
    def install(self,base,root,store,refs,value):
        z=base/"mod.zip"
        with zipfile.ZipFile(z,"w") as f:
            for ref in refs:f.writestr(ref[:2]+"/"+ref,value)
        return apply_zip(z,root,store,sha(z))[0]
    def test_selective_restore_and_undo(self):
        with tempfile.TemporaryDirectory() as d:
            base,root,store=self.fixture(d)
            a,b=("ab123456","cd123456")
            first=self.install(base,root,store,[a,b],b"UnityFS\0new")
            tx,count=execute(plan(root,store,refs=[a]))
            self.assertEqual(count,1)
            self.assertEqual((root/"ab"/a).read_bytes(),b"UnityFS\0old")
            self.assertEqual((root/"cd"/b).read_bytes(),b"UnityFS\0new")
            self.assertEqual(modification_index(root,store)[0][a]["status"],"mod_restored_previous")
            with self.assertRaises(ValueError):restore(root,store,first)
            restore(root,store,tx)
            self.assertEqual((root/"ab"/a).read_bytes(),b"UnityFS\0new")
    def test_batch_chain_and_stale_plan(self):
        with tempfile.TemporaryDirectory() as d:
            base,root,store=self.fixture(d);a="ab123456"
            one=self.install(base,root,store,[a],b"UnityFS\0first")
            two=self.install(base,root,store,[a],b"UnityFS\0second")
            with self.assertRaises(ValueError):plan(root,store,operations=[one])
            report=plan(root,store,operations=[one,two])
            self.install(base,root,store,["cd123456"],b"UnityFS\0other")
            with self.assertRaises(ValueError):execute(report)
            execute(plan(root,store,operations=[one,two]))
            self.assertEqual((root/"ab"/a).read_bytes(),b"UnityFS\0old")
    def test_overframe_group_only(self):
        with tempfile.TemporaryDirectory() as d:
            base,root,store=self.fixture(d);a="ab123456";gate="22817d01"
            changes=[(r,sha(root/r[:2]/r),b"UnityFS\0new") for r in (a,gate)]
            tx,_=apply_prepared(root,store,gate,changes,"test")
            with self.assertRaises(ValueError):plan(root,store,refs=[a])
            undo,count=execute(plan(root,store,operations=[tx]))
            self.assertEqual(count,2)
            self.assertEqual((root/"22"/gate).read_bytes(),b"UnityFS\0old")
            restore(root,store,undo)
            self.assertEqual((root/"22"/gate).read_bytes(),b"UnityFS\0new")
