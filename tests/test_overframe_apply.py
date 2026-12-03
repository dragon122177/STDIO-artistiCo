import tempfile,unittest,struct
from pathlib import Path
from types import SimpleNamespace as N
from unittest.mock import patch
from core.transactions.resource_transaction import apply_prepared,restore,sha
from core.overframes.overframe_apply import merge_registry,card_texture
from core.resources.bundle_writer import digest

class OverframeApplyTests(unittest.TestCase):
    def test_append_preserves_existing(self):
        prefix=b"UnityFS\0"
        original=struct.pack("<HH",100,200)
        class Asset:
            def __init__(self,payload):
                self.m_Name="of_card_asset";self.m_Script=payload.decode("utf-8","surrogateescape")
            def save(self):pass
        def load(raw):
            value=Asset(raw[len(prefix):])
            obj=N(type=N(name="TextAsset"),path_id=1,assets_file=N(name="CAB-test"),read=lambda:value)
            return N(objects=[obj],file=N(save=lambda **_:prefix+value.m_Script.encode("utf-8","surrogateescape")))
        result,plan=merge_registry(prefix+original,[{"artId":100,"overframeBaseId":200},{"artId":300,"overframeBaseId":300}],load)
        self.assertEqual(result,prefix+original+struct.pack("<HH",300,300))
        self.assertEqual(plan["existing"],[(100,200)])
        with self.assertRaises(ValueError):merge_registry(prefix+original,[{"artId":100,"overframeBaseId":999}],load)
    def test_art_texture_selection(self):
        def obj(name):return N(type=N(name="Texture2D"),path_id=5,read=lambda:N(m_Name=name,m_Width=512,m_Height=512))
        self.assertEqual(card_texture(N(objects=[obj("unrelated"),obj("123")]),123)["index"],1)
        with self.assertRaises(ValueError):card_texture(N(objects=[obj("123"),obj("123")]),123)
    def test_combined_restore_and_order(self):
        with tempfile.TemporaryDirectory() as d:
            base=Path(d);root=base/"game"/"LocalData"/"p"/"0000"
            ids=("ab123456","22817d01")
            files=[]
            for ref in ids:
                p=root/ref[:2]/ref;p.parent.mkdir(parents=True);p.write_bytes(b"UnityFS\0old"+ref.encode());files.append(p)
            originals=[p.read_bytes() for p in files]
            changes=[(p.name,sha(p),b"UnityFS\0new"+p.name.encode()) for p in files]
            from core.transactions import resource_transaction as tx
            real=tx.replace_verified;order=[]
            def track(dest,source,*args):
                order.append(dest.name);return real(dest,source,*args)
            with patch("core.transactions.resource_transaction.replace_verified",side_effect=track):
                txid,count=apply_prepared(root,base/"backups",ids[1],changes,"test")
                self.assertEqual(count,1)
                self.assertEqual(order,list(ids))
                restore(root,base/"backups",txid)
                self.assertEqual(order,list(ids)+list(reversed(ids)))
            self.assertEqual([p.read_bytes() for p in files],originals)
    def test_gate_failure_rolls_back_card(self):
        with tempfile.TemporaryDirectory() as d:
            base=Path(d);root=base/"game"/"LocalData"/"p"/"0000"
            changes=[];files=[]
            for ref in ("ab123456","22817d01"):
                p=root/ref[:2]/ref;p.parent.mkdir(parents=True);p.write_bytes(b"UnityFS\0old");files.append(p)
                changes.append((ref,sha(p),b"UnityFS\0new"))
            from core.transactions import resource_transaction as tx
            real=tx.replace_verified
            def fail(dest,source,*args):
                if dest.name=="22817d01" and source.parent.name=="after":raise OSError("synthetic gate failure")
                return real(dest,source,*args)
            with patch("core.transactions.resource_transaction.replace_verified",side_effect=fail):
                with self.assertRaisesRegex(RuntimeError,"previous bytes restored"):
                    apply_prepared(root,base/"backups","22817d01",changes,"test")
            self.assertEqual([p.read_bytes() for p in files],[b"UnityFS\0old"]*2)
