import io,json,tempfile,unittest,hashlib
from pathlib import Path
from unittest.mock import patch
import release_updater as r

class Response(io.BytesIO):
    def geturl(self):return "https://release-assets.githubusercontent.com/test"

class ReleaseUpdateTests(unittest.TestCase):
    def record(self,payload=b"test"):
        return {"version":"9.0.0","sha256":hashlib.sha256(payload).hexdigest(),"size":len(payload),"url":"https://github.com/owner/repo/releases/download/v9.0.0/"+r.ASSET}
    def test_release_metadata(self):
        record=self.record()
        asset={"name":r.ASSET,"size":record["size"],"digest":"sha256:"+record["sha256"],"browser_download_url":record["url"]}
        data={"tag_name":"v9.0.0","draft":False,"prerelease":False,"assets":[asset]}
        self.assertEqual(r.release_info("owner/repo",lambda _:Response(json.dumps(data).encode())),record)
        asset["digest"]=None
        with self.assertRaises(ValueError):r.release_info("owner/repo",lambda _:Response(json.dumps(data).encode()))
    def test_download_hash_and_pointer(self):
        with tempfile.TemporaryDirectory() as d,patch.object(r.updater,"settings_path",return_value=Path(d)/"auto.txt"):
            record=self.record()
            with self.assertRaises(ValueError):r.download("owner/repo",record,lambda _:Response(b"evil"))
            self.assertFalse(r.path_for("owner/repo",record).exists())
            dest=r.download("owner/repo",record,lambda _:Response(b"test"))
            r.updater.write_setting(r.store("owner/repo")/"current.json",json.dumps(record))
            self.assertEqual(r.installed("owner/repo"),dest)
            self.assertIsNone(r.installed("other/repo"))
            dest.write_bytes(b"evil")
            self.assertIsNone(r.installed("owner/repo"))
    def test_failed_package_does_not_activate(self):
        with tempfile.TemporaryDirectory() as d,patch.object(r.updater,"settings_path",return_value=Path(d)/"auto.txt"),patch.object(r,"release_info",return_value=self.record()),patch.object(r,"download",return_value=Path(d)/"bad.exe"),patch.object(r.subprocess,"run",return_value=type("R",(),{"returncode":1})()):
            with self.assertRaises(RuntimeError):r.update("owner/repo")
            self.assertFalse((r.store("owner/repo")/"current.json").exists())
    def test_numeric_versions(self):
        self.assertGreater(r.version_tuple("0.1.100"),r.version_tuple("0.1.99"))
        for value in ("../1.2.3","1.2.3-beta","v1.2.3/"):
            with self.assertRaises(ValueError):r.version_tuple(value)
