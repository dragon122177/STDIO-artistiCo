import unittest,struct,zlib,tempfile
from unittest.mock import patch
from pathlib import Path
from types import SimpleNamespace as N
from core.catalog.game_catalog import transform,decode_payloads,parse_names,illustration_ids,scan_art,coverage_rows
from core.resources.thumbnails import thumbnail,selected_card_image
from core.catalog.library import Library,write_overframe
from PIL import Image

class GameCatalogTests(unittest.TestCase):
    def test_decode_names(self):
        index=b"".join(struct.pack("<II",x,0) for x in (0,0,6,11))
        names=b"Alpha\0Beta\0"
        props=b"\0"*8+struct.pack("<HBBI",101,0,0,0)+struct.pack("<HBBI",102,0,0,0)
        data={k:transform(zlib.compress(v),0x173) for k,v in {"indx":index,"name":names,"prop":props}.items()}
        self.assertEqual(decode_payloads(data),{101:"Alpha",102:"Beta"})
        with self.assertRaises(ValueError):parse_names(index,b"a",props)
    def test_container_gate(self):
        obj=N(type=N(name="Texture2D"),read=lambda:N(m_Name="123"))
        self.assertEqual(illustration_ids(N(container={"assets/card/images/illust/tcg/a":None},objects=[obj])),{123})
        self.assertEqual(illustration_ids(N(container={"assets/icon/a":None},objects=[obj])),set())
    def test_thumb_package(self):
        with tempfile.TemporaryDirectory() as d:
            base=Path(d);lib=Library(base/"lib");p=base/"a.overframes"
            write_overframe(p,{"cardId":1,"artId":1,"overframeBaseId":1,"name":"A","bundle":"ab123456"},Image.new("RGBA",(704,1024),"red"))
            lib.import_package(p,"overframes")
            row=lib.rows("overframes")[0]
            self.assertEqual(selected_card_image(lib,row,[]).size,(704,1024))
            a=thumbnail(lib,row,[])
            b=thumbnail(lib,row,[])
            self.assertLessEqual(a.height,160)
            self.assertEqual(a.tobytes(),b.tobytes())

    def test_coverage_candidates_never_resolve_ambiguity(self):
        rows=coverage_rows({1:"A",2:"B",3:"C"},{1:["ab123456","ab123456"],2:["cd123456","ab123456"]})
        self.assertEqual([r["status"] for r in rows],["unique","ambiguous","missing"])
        self.assertEqual(rows[1]["bundles"],["ab123456","cd123456"])

    def test_inventory_progress_and_cancel(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);folder=root/"ab";folder.mkdir()
            for ref in ("ab000001","ab000002"):
                (folder/ref).write_bytes(b"UnityFS\0"+b"0"*16384)
            obj=N(type=N(name="Texture2D"),read=lambda:N(m_Name="123"))
            env=N(container={"assets/card/images/illust/tcg/a":None},objects=[obj])
            events=[]
            cards,report=scan_art([root],{123:"A"},lambda _:env,progress=lambda *e:events.append(e))
            self.assertEqual(report["visited"],2)
            self.assertEqual(report["ambiguous"],1)
            self.assertEqual(events[0],("art",0,0,2))
            self.assertEqual(events[-1],("art",2,1,2))
            def cancel(*_):raise InterruptedError("cancelled")
            with self.assertRaises(InterruptedError):
                scan_art([root],{123:"A"},lambda _:env,progress=cancel)

    def test_raw_container_fallback(self):
        texture=N(type=N(name="Texture2D"),read=lambda:N(m_Name="15287"))
        bundle=N(type=N(name="AssetBundle"),read=lambda:N(m_Container=[("assets/card/images/illust/tcg/15287",None)]))
        self.assertEqual(illustration_ids(N(container={},objects=[bundle,texture])),{15287})
        bundle.read=lambda:N(m_Container=[("assets/card/images/illust/tcg/15287_info",None)])
        self.assertEqual(illustration_ids(N(container={},objects=[bundle,texture])),set())

    def test_direct_preview_checks_path_and_unique_texture_without_container_index(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);p=root/"ca"/"cae1e01a";p.parent.mkdir()
            p.write_bytes(b"UnityFS\0fixture")
            row={"id":"15287","bundle":p.name,"card":{"artId":15287,"catalogMethod":"direct_path"},"package":None}
            texture=N(type=N(name="Texture2D"),path_id=7,read=lambda:N(m_Name="15287",m_Width=8,m_Height=8,image=Image.new("RGBA",(8,8),"red")))
            env=N(container={},objects=[texture])
            with patch("core.resources.thumbnails.reader",return_value=env):
                self.assertEqual(selected_card_image(None,row,[root]).getpixel((0,0)),(255,0,0,255))
                env.objects=[texture,texture]
                with self.assertRaisesRegex(ValueError,"found 2"):selected_card_image(None,row,[root])
                env.objects=[texture]
                row["card"]["artId"]=123
                with self.assertRaisesRegex(ValueError,"expected artwork path"):selected_card_image(None,row,[root])
