"""Opt-in graphical integration check, isolated from personal settings and game files."""
import os,tempfile
from pathlib import Path
from unittest.mock import patch
from PIL import Image
from studio import Studio
from core.catalog.library import read_overframes,load_applied
from visual_library import PAGE_SIZE
from core.imaging.art_stage import Placement

def run(lang):
    with tempfile.TemporaryDirectory() as temp:
        base=Path(temp);settings=base/"VHStudioArt";settings.mkdir()
        (settings/"language.txt").write_text(lang,encoding="utf-8")
        with patch.dict(os.environ,{"LOCALAPPDATA":temp,"VH_STUDIO_SKIP_CHECK":"1","VH_STUDIO_SKIP_GAME":"1"}):
            app=Studio()
            errors=[]
            app.report_callback_exception=lambda *args:errors.append(str(args[1]))
            try:
                app.update()
                assert app.update_source_button.winfo_toplevel()==app
                assert str(app.update_source_button).startswith(str(app.settings_tab)+".")
                assert str(app.language_box).startswith(str(app.settings_tab)+".")
                assert app.check_button.winfo_ismapped()
                assert app.workspace.catalog_bar.winfo_exists()
                with patch("studio.simpledialog.askstring",return_value="owner/project"),patch("studio.messagebox.askyesno",return_value=True):
                    app.update_source_button.invoke()
                import updater
                assert updater.load_source()=="owner/project" and not app.auto.get()
                assert len(app.editor.frame_paths)==34,"Missing bundled frames"
                card={"cardId":123,"name":"Smoke fixture","bundle":"ab123456","artId":123,"overframeBaseId":123,"cardType":"Link"}
                app.workspace.lib.state["cards"]=[card]
                app.workspace.render()
                assert len(app.workspace.views["cards"])==1
                assert "cards" in app.workspace.card_previews
                ws=app.workspace
                assert ws.page_size==PAGE_SIZE
                ws.lib.state["cards"]=[card,{**card,"cardId":9,"artId":9,"overframeBaseId":9,"name":"Zeta","bundle":"cd123456"}]
                ws.sort_choice.current(2);ws.render()
                assert [r["card"]["cardId"] for r in ws.views["cards"]]==[9,123]
                ws.favorite_only.set(True);ws.render();assert not ws.views["cards"]
                ws.reset_filters_button.invoke();ws.render()
                assert ws.sort_choice.current()==0 and not ws.favorite_only.get()
                assert len(ws.views["cards"])==2
                ws.lib.state["cards"]=[card];ws.render()
                assert ws.views["cards"][0]["registry"]=="reg_unknown"
                ws.registry_choice.current(1);ws.render()
                assert not ws.views["cards"]
                ws.registry_choice.current(0);ws.render()
                gallery=ws.galleries["cards"]
                assert len(gallery.tiles)==1
                gallery.select(0)
                assert ws.chosen("cards")["card"]["cardId"]==123
                ws.gallery_enabled.set(False);ws.switch_view()
                assert ws.page_size==400 and not gallery.rows
                ws.gallery_enabled.set(True);ws.switch_view()
                assert ws.page_size==PAGE_SIZE
                ed=app.editor
                assert ed.open_card(card,None,auto_frame=True)
                assert ed.style=="Link"
                bg=base/"bg.png";person=base/"person.png"
                Image.new("RGBA",(704,1024),"blue").save(bg)
                Image.new("RGBA",(704,1024),(255,0,0,128)).save(person)
                with patch("editor.filedialog.askopenfilename",return_value=str(bg)):ed.bg_pick_button.invoke()
                assert ed.controls.index("current")==1
                with patch("editor.filedialog.askopenfilename",return_value=str(person)):ed.subject_pick_button.invoke()
                assert ed.controls.index("current")==0
                assert ed.apply_button.cget("text")==app.t("apply_custom_now")
                assert ed.frame_pick_button.cget("text")==app.t("frame_gallery")
                assert ed.placement(ed.subject_vars)==Placement(full_canvas=True)
                ed.set_link_mask(129)
                result=ed.result()
                ed.render()
                assert ed.preview_image is not None,ed.status.get()
                assert ed.preview_image.tobytes()==result.tobytes()
                project=base/"test.vhproject";package=base/"test.overframes"
                with patch.object(ed,"destination",return_value=project):ed.save_project()
                assert project.is_file(),ed.status.get()
                with patch.object(ed,"destination",return_value=package):ed.export_package()
                assert read_overframes(package)["cards"][0]["cardId"]==123
                assert load_applied(package,123).tobytes()==result.tobytes()
                assert ed.clear(False)
                with patch("editor.filedialog.askopenfilename",return_value=str(project)):ed.open_project()
                assert ed.link_mask==129
                assert ed.result().tobytes()==result.tobytes()
                app.update()
                assert not errors,errors
            finally:app.destroy()
def run_auto_connection():
    import time
    from core.resources.asset_reader import roots
    from unittest.mock import Mock
    with tempfile.TemporaryDirectory() as temp:
        base=Path(temp).resolve()
        primary=base/"game"/"LocalData"/"ab123456"/"0000"
        (primary/"ab").mkdir(parents=True)
        profile={"primary":primary,"fallback":None,"install":base/"game"}
        card={"cardId":123,"name":"Auto fixture","bundle":"ab123456","artId":123,"overframeBaseId":None,"cardType":"Link"}
        report={"decoded_names":1,"matched":1,"added":1,"ambiguous":0,"conflicts":0,"unreadable":0}
        def extract(lib,locations,overrides=None,progress=None,fast=False):
            assert fast
            assert locations==[primary]
            lib.state["cards"]=[card]
            return report
        def pump(app):
            deadline=time.monotonic()+10
            while app.workspace.busy and time.monotonic()<deadline:
                app.update();time.sleep(.02)
            assert not app.workspace.busy
        with patch.dict(os.environ,{"LOCALAPPDATA":temp,"VH_STUDIO_SKIP_CHECK":"1","VH_STUDIO_SKIP_GAME":"1"}):
            with patch("ui.resource_actions.profile_candidates",return_value=[profile]),patch("ui.resource_actions.game_paths",return_value=[]),patch("ui.resource_actions.update_library",side_effect=extract) as read:
                app=Studio()
                try:
                    app.workspace.auto_connect_game();pump(app)
                    assert roots()==[primary]
                    assert len(app.workspace.views["cards"])==1
                    assert read.call_count==1
                    app.workspace.auto_connect_game();pump(app)
                    assert read.call_count==1,"Cached catalog must not rescan"
                    app.workspace.load_game_cards();pump(app)
                    assert read.call_count==2,"Explicit retry must rescan"
                    with patch.object(app.workspace,"select_profile") as choose:
                        app.workspace.finish_auto_profiles([profile,profile])
                        choose.assert_called_once()
                    assert roots()==[primary],"Ambiguous discovery must not overwrite roots"
                finally:app.destroy()

if __name__=="__main__":
    for language in ("es-ES","en-US"):run(language)
    run_auto_connection()
    print("GUI smoke passed: both languages, frames, prepared layers, Link markers and project/package round trip.")
