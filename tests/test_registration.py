import tempfile,unittest,zipfile,json,struct
from pathlib import Path
from types import SimpleNamespace as N
from core.overframes.registration import unpack,resolve_card,plan_additions,read_table
from core.overframes.overframe_collection import collect
from core.catalog.library import write_overframe,read_overframes
from core.imaging.compositor import available,Image

class RegistryTests(unittest.TestCase):
    def test_raw_and_plan(self):
        pairs=unpack(struct.pack("<HHHH",10,20,50,60))
        card={"cardId":1,"name":"Example","bundle":"ab123456","artId":None,"overframeBaseId":None}
        a,registered=resolve_card(card,{"name":"10"},pairs)
        self.assertTrue(registered);self.assertEqual(a["overframeBaseId"],20)
        b,registered=resolve_card(card,{"name":"11"},pairs)
        self.assertFalse(registered);self.assertEqual(b["overframeBaseId"],11)
        report=plan_additions(pairs,[a,b,{"artId":50,"overframeBaseId":61}])
        self.assertEqual(report["existing"],[(10,20)])
        self.assertEqual(report["additions"],[(11,11)])
        self.assertEqual(report["conflicts"],[(50,60,61)])
        with self.assertRaises(ValueError):resolve_card(card,{"name":"not an id"},pairs)
        with self.assertRaises(ValueError):unpack(b"bad")
    def test_text_binary(self):
        raw=struct.pack("<HH",65535,500)
        obj=N(type=N(name="TextAsset"),read=lambda:N(m_Name="of_card_asset",m_Script=raw.decode("utf-8","surrogateescape")))
        self.assertEqual(read_table("unused",lambda _:N(objects=[obj])),((65535,500),))
        with self.assertRaises(ValueError):read_table("unused",lambda _:N(objects=[obj,obj]))

@unittest.skipUnless(available(),"Pillow required")
class MergeTests(unittest.TestCase):
    def test_merge_and_preserve_layer(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);a=root/"a.overframes";b=root/"b.overframes";out=root/"both.overframes"
            image=Image.new("RGBA",(704,1024),(5,10,20,255))
            for p,i,ref in ((a,1,"ab123456"),(b,2,"cd123456")):
                write_overframe(p,{"cardId":i,"artId":i,"overframeBaseId":i,"name":str(i),"bundle":ref},image)
            with zipfile.ZipFile(a) as z:
                manifest=json.loads(z.read("manifest.json"));card=manifest["cards"][0];raw=z.read(card["appliedPng"])
            card["hasEditLayer"]=True;card["editLayer"]={"version":1,"subjectPng":"subject.png","custom":42}
            with zipfile.ZipFile(a,"w") as z:
                z.writestr("manifest.json",json.dumps(manifest));z.writestr(card["appliedPng"],raw);z.writestr("subject.png",raw)
            old=a.read_bytes()
            self.assertEqual(collect([(a,1),(b,2)],out),2)
            result=read_overframes(out)
            self.assertEqual(result["cards"][0]["editLayer"]["custom"],42)
            with zipfile.ZipFile(out) as z:self.assertEqual(z.read(result["cards"][0]["editLayer"]["subjectPng"]),raw)
            self.assertEqual(a.read_bytes(),old)
            with self.assertRaises(FileExistsError):collect([(a,1)],out)
            with self.assertRaises(ValueError):collect([(a,1),(a,1)],root/"duplicate.overframes")
