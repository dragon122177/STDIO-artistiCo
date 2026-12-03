import hashlib,json,tempfile,unittest,zipfile
from pathlib import Path
from core.catalog.animation_catalog import bundle_id,decode_catalog,parse_catalog,audit
from core.catalog.library import read_bundles
from core.transactions.resource_transaction import preview,apply_zip,restore

class AnimationTests(unittest.TestCase):
    def test_crc_and_catalog(self):
        root="Duel/Timeline/Duel/MonsterCutIn/tcg/P19172/"
        self.assertEqual(bundle_id(root+"P19172Timeline"),"870e1b5e")
        self.assertEqual(bundle_id("manifest_tcg"),"70e201b4")
        doc={"informations":[{"assetName":root+"SD/P19172","dependencies":[root+"P19172Timeline"]},{"assetName":root+"P19172Timeline","dependencies":[]}]}
        raw=json.dumps(doc).encode()
        self.assertEqual(parse_catalog(raw),parse_catalog(decode_catalog(raw)))
        with tempfile.TemporaryDirectory() as d:
            p=Path(d);manifest=p/"70e201b4";manifest.write_bytes(decode_catalog(raw))
            z=p/"anim.zip";ref=bundle_id(root+"SD/P19172")
            with zipfile.ZipFile(z,"w") as a:
                a.writestr("0000/"+ref[:2]+"/"+ref,b"UnityFS\0test")
                a.writestr("Installation.txt","- Example (ID: 19172)")
            report=audit(z,manifest,[])
            self.assertEqual(report["animations"][0]["packaged"],1)
            self.assertEqual(report["animations"][0]["missing_or_invalid"],1)
            self.assertFalse(report["metadata_verified"])
    def test_direct_zip_and_compatibility(self):
        with tempfile.TemporaryDirectory() as d:
            base=Path(d);root=base/"game"/"LocalData"/"p"/"0000";ref="ab123456"
            dest=root/"ab"/ref;dest.parent.mkdir(parents=True)
            old=b"UnityFS\0old";new=b"UnityFS\0new";dest.write_bytes(old)
            entry="0000/ab/"+ref
            doc={"format":"vh-direct-mod-1","name":"Test","animations":[{"id":123,"name":"Test"}],"files":[{"path":entry,"animation_id":123,"original_sha1_16":hashlib.sha1(old).hexdigest()[:16],"modified_sha1_16":hashlib.sha1(new).hexdigest()[:16],"sha256":hashlib.sha256(new).hexdigest()}]}
            package=base/"anim.zip"
            def write(data):
                with zipfile.ZipFile(package,"w") as z:z.writestr(entry,data);z.writestr("manifest.json",json.dumps(doc))
            write(new)
            self.assertEqual(read_bundles(package),[ref])
            info=preview(package,root)
            dest.write_bytes(b"UnityFS\0different")
            with self.assertRaises(ValueError):apply_zip(package,root,base/"backups",info["package_hash"])
            dest.write_bytes(old)
            ident,_=apply_zip(package,root,base/"backups",info["package_hash"])
            self.assertEqual(dest.read_bytes(),new)
            restore(root,base/"backups",ident)
            self.assertEqual(dest.read_bytes(),old)
            write(b"UnityFS\0tampered")
            with self.assertRaises(ValueError):read_bundles(package)
