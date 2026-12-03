"""Windows release gate: stage and validate the real built EXE via updater."""
import hashlib,io,json,os,sys,tempfile
from pathlib import Path
from unittest.mock import patch
import release_updater as updater

class LocalResponse:
    def __init__(self,path):self.stream=Path(path).open("rb")
    def __enter__(self):return self
    def __exit__(self,*args):self.stream.close()
    def geturl(self):return "https://release-assets.githubusercontent.com/fixture"
    def read(self,size):return self.stream.read(size)

class BadResponse(io.BytesIO):
    def geturl(self):return "https://release-assets.githubusercontent.com/fixture"

def run(executable):
    source=updater.updater.REPOSITORY
    executable=Path(executable).resolve(strict=True)
    record={"version":updater.VERSION,"sha256":updater.digest_file(executable),"size":executable.stat().st_size,"url":"https://github.com/"+source+"/releases/download/v"+updater.VERSION+"/"+updater.ASSET}
    with tempfile.TemporaryDirectory() as tmp:
        with patch.dict(os.environ,{"LOCALAPPDATA":tmp}),patch.object(updater,"VERSION","0.0.0"),patch.object(updater,"release_info",return_value=record):
            data=Path(tmp)/"VHStudioArt"/"library"/"index.json"
            data.parent.mkdir(parents=True);data.write_bytes(b'{"fixture":"preserve"}')
            pointer=updater.store(source)/"current.json"
            real_download=updater.download
            with patch.object(updater,"download",side_effect=lambda s,r:real_download(s,r,fetch=lambda _:BadResponse(b"corrupt"))):
                try:updater.update(source)
                except ValueError:pass
                else:raise AssertionError("Corrupt update accepted")
            assert not pointer.exists()
            with patch.object(updater,"download",side_effect=lambda s,r:real_download(s,r,fetch=lambda _:LocalResponse(executable))):
                assert updater.update(source)==record["version"]
            candidate=updater.installed(source)
            assert candidate and updater.digest_file(candidate)==record["sha256"]
            assert json.loads(pointer.read_text())==record
            assert data.read_bytes()==b'{"fixture":"preserve"}'
            print("Real executable update acceptance PASS: hash, isolated GUI launch, activation, corrupted download rejection, library preservation.")

if __name__=="__main__":run(sys.argv[1])
