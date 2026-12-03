import tempfile,unittest,zipfile
from pathlib import Path
from unittest.mock import patch
from core.transactions.resource_transaction import preview,apply_zip,restore,list_transactions,sha
from core.transactions import resource_transaction as tx

class TransactionTests(unittest.TestCase):
    def fixture(self,tmp):
        root=Path(tmp)/"game"/"LocalData"/"p"/"0000"
        files={}
        for ref in ("ab123456","cd123456"):
            p=root/ref[:2]/ref;p.parent.mkdir(parents=True)
            p.write_bytes(b"UnityFS\0old"+ref.encode());files[ref]=p
        package=Path(tmp)/"mod.zip"
        with zipfile.ZipFile(package,"w") as z:
            for ref in files:z.writestr("0000/"+ref[:2]+"/"+ref,b"UnityFS\0new"+ref.encode())
        return root,files,package,Path(tmp)/"backups"
    def test_apply_restore(self):
        with tempfile.TemporaryDirectory() as d:
            root,files,z,store=self.fixture(d)
            before={k:p.read_bytes() for k,p in files.items()}
            info=preview(z,root)
            txid,count=apply_zip(z,root,store,info["package_hash"])
            self.assertEqual(count,2)
            self.assertEqual(list_transactions(store,root)[0]["state"],"applied")
            for ref,p in files.items():self.assertEqual(p.read_bytes(),b"UnityFS\0new"+ref.encode())
            self.assertEqual(restore(root,store,txid),2)
            for ref,p in files.items():self.assertEqual(p.read_bytes(),before[ref])
            self.assertEqual(list_transactions(store,root),[])
    def test_rollback_mid_apply(self):
        with tempfile.TemporaryDirectory() as d:
            root,files,z,store=self.fixture(d)
            before={k:p.read_bytes() for k,p in files.items()}
            real=tx.replace_verified
            def fail(dest,source,*args):
                if source.parent.name=="after" and dest.name=="cd123456":raise OSError("synthetic failure")
                return real(dest,source,*args)
            with patch("core.transactions.resource_transaction.replace_verified",side_effect=fail):
                with self.assertRaisesRegex(RuntimeError,"original resources restored"):
                    apply_zip(z,root,store,sha(z))
            for ref,p in files.items():self.assertEqual(p.read_bytes(),before[ref])
    def test_conflict_and_missing(self):
        with tempfile.TemporaryDirectory() as d:
            root,files,z,store=self.fixture(d)
            txid,_=apply_zip(z,root,store,sha(z))
            files["cd123456"].write_bytes(b"UnityFS\0outside edit")
            unchanged=files["ab123456"].read_bytes()
            with self.assertRaises(ValueError):restore(root,store,txid)
            self.assertEqual(files["ab123456"].read_bytes(),unchanged)
            self.assertEqual(list_transactions(store,root)[0]["state"],"recovery_required")
            files["cd123456"].unlink()
            with self.assertRaises(OSError):preview(z,root)
    def test_reserved_gate(self):
        with tempfile.TemporaryDirectory() as d:
            root,files,z,store=self.fixture(d)
            with zipfile.ZipFile(z,"w") as a:a.writestr("22/22817d01",b"UnityFS\0gate")
            with self.assertRaises(ValueError):preview(z,root)
