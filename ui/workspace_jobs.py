"""Shared background job lifecycle and UI result dispatch.
Methods operate on the shared Workspace instance; no independent state.
"""
import queue, threading
from tkinter import messagebox
from core.imaging.art_stage import legacy_layers
from transaction_ui import confirm_apply, confirm_overframe, confirm_restore_preview
import patch_recovery_ui

class WorkspaceJobs:
    def ready(self):
        return self.lib is not None and not self.busy and not self.texture_open and self.allowed()

    def error(self,e):messagebox.showerror("VH Studio Art",self.t("editor_error",error=str(e)))

    def job(self,work):
        if not self.ready():return
        if self.registry_snapshot is not None:
            self.registry_snapshot=None;self.registry_choice.current(0);self.render()
        self.busy=True;self.status.set(self.t("library_work"))
        def run():
            try:self.events.put((True,work()))
            except Exception as e:self.events.put((False,str(e)))
        threading.Thread(target=run,daemon=True).start()

    def poll(self):
        progress=getattr(self,"catalog_progress",None)
        if progress is not None:
            latest=None
            try:
                while True:latest=progress.get_nowait()
            except queue.Empty:pass
            if latest:
                stage,visited,matched,total=latest
                if not getattr(self,"catalog_cancel",None) or not self.catalog_cancel.is_set():
                    if stage in ("art","direct") and total:
                        self.catalog_bar.stop();self.catalog_bar.configure(mode="determinate",maximum=total,value=visited)
                        self.status.set(self.t("scan_direct_progress" if stage=="direct" else "scan_progress_total",visited=visited,total=total,matched=matched))
                    else:
                        self.status.set(self.t("scan_metadata_count",visited=visited,matched=matched) if stage=="metadata" and visited else self.t("game_read_metadata") if stage=="metadata" else self.t("scan_inventory"))
        try:ok,result=self.events.get_nowait()
        except queue.Empty:
            self.parent.after(100,self.poll);return
        self.busy=False
        self.catalog_progress=None
        if progress is not None:
            self.catalog_bar.stop();self.catalog_bar.configure(mode="determinate",maximum=100,value=0)
            self.catalog_cancel_button.configure(state="disabled")
            self.catalog_cancel=None
        if ok:
            if isinstance(result,tuple) and result[0]=="transaction_preview":
                confirm_apply(self,result)
            elif isinstance(result,tuple) and result[0]=="restore_preview":
                confirm_restore_preview(self,result)
            elif isinstance(result,tuple) and result[0]=="patch_scan":
                patch_recovery_ui.review(self,result[1])
            elif isinstance(result,tuple) and result[0]=="patch_prepared":
                patch_recovery_ui.confirm(self,result)
            elif isinstance(result,tuple) and result[0]=="direct_preview":
                self.confirm_direct(result)
            elif isinstance(result,tuple) and result[0]=="direct_applied":
                self.availability={};self.availability_roots=();self.mod_index={};self.mod_root=None;self.render()
                tx,count=result[1]
                message=self.t("direct_success",count=count,tx=tx)
                self.status.set(message)
                if self.direct_status is not None:self.direct_status.set(message);self.direct_status=None
                messagebox.showinfo("VH Studio Art",message)
            elif isinstance(result,tuple) and result[0]=="overframe_preview":
                confirm_overframe(self,result)
            elif isinstance(result,tuple) and result[0] in ("auto_profiles","auto_saved_roots"):
                try:
                    if result[0]=="auto_profiles":self.finish_auto_profiles(result[1])
                    else:self.use_game_roots(*result[1])
                except Exception as exc:
                    self.root_status.set(self.t("resource_disconnected"))
                    self.status.set(self.t("game_catalog_error",error=str(exc)))
            elif isinstance(result,tuple) and result[0]=="auto_discovery_error":
                self.root_status.set(self.t("resource_disconnected"))
                self.status.set(self.t("game_catalog_error",error=result[1]))
            elif isinstance(result,tuple) and result[0]=="auto_catalog_cancelled":
                self.status.set(self.t("scan_cancelled"))
            elif isinstance(result,tuple) and result[0]=="auto_catalog_error":
                self.status.set(self.t("game_catalog_error",error=result[1]))
            elif isinstance(result,tuple) and result[0]=="profiles":
                self.status.set(self.t("library_hint"))
                try:self.finish_auto_profiles(result[1])
                except Exception as exc:self.error(exc)
            elif isinstance(result,tuple) and result[0]=="availability":
                _,self.availability_roots,self.availability=result
                self.render();self.status.set(self.t("availability_done",count=len(self.availability)))
            elif isinstance(result,tuple) and result[0]=="types_refreshed":
                self.render();self.status.set(self.t("types_refresh_done",**result[1]))
            elif isinstance(result,tuple) and result[0]=="extracted":
                self.availability={};self.availability_roots=();self.render()
                self.status.set(self.t("scan_direct_done" if result[1].get("method")=="direct" else "extract_done",**result[1]))
                if progress is not None:self.catalog_bar.configure(value=100)
            elif isinstance(result,tuple) and result[0]=="art_review":
                self.status.set(self.t("library_hint"));self.show_art_review(result[1])
            elif isinstance(result,tuple) and result[0]=="catalog_coverage":
                _,report,dest=result
                self.status.set(self.t("catalog_coverage_done",path=dest,**report["summary"]));messagebox.showinfo("VH Studio Art",self.status.get())
            elif isinstance(result,tuple) and result[0]=="mods":
                _,self.mod_root,(self.mod_index,errors)=result
                self.render();self.status.set(self.t("mods_done",count=len(self.mod_index),errors=errors))
            elif isinstance(result,tuple) and result[0]=="legacy_imported":
                self.render();self.status.set(self.t("legacy_import_done",**result[1]))
            elif isinstance(result,tuple) and result[0]=="legacy_layers":
                card,legacy=result[1]
                self.status.set(self.t("library_hint"));self.open_editor(card,None,legacy)
            elif isinstance(result,tuple) and result[0]=="editor_identity":
                meta,registered=result[2]
                if messagebox.askyesno("VH Studio Art",self.t("identity_confirm",art=meta["artId"],base=meta["overframeBaseId"],state=self.t("identity_registered" if registered else "identity_new"))):
                    result[1](meta)
                self.status.set(self.t("library_hint"))
            elif isinstance(result,tuple) and result[0]=="link_markers":
                result[1](result[2]);self.status.set(self.t("link_loaded"));messagebox.showinfo("VH Studio Art",self.t("link_loaded"))
            elif isinstance(result,tuple) and result[0]=="individual_restore_preview":
                self.confirm_individual_restore(result[1])
            elif isinstance(result,tuple) and result[0]=="individual_restored":
                self.availability={};self.availability_roots=();self.mod_index={};self.mod_root=None;self.render()
                self.status.set(self.t("individual_restore_done",tx=result[1]));messagebox.showinfo("VH Studio Art",self.status.get())
            elif isinstance(result,tuple) and result[0]=="gate_toggle_preview":
                self.confirm_gate_toggle(result)
            elif isinstance(result,tuple) and result[0]=="gate_batch_preview":
                self.confirm_gate_batch(result)
            elif isinstance(result,tuple) and result[0]=="gate_toggled":
                self.availability={};self.availability_roots=();self.mod_index={};self.mod_root=None;self.render()
                self.registry_snapshot=None;self.render()
                self.status.set(self.t("gate_toggle_done",tx=result[1]));messagebox.showinfo("VH Studio Art",self.status.get())
            elif isinstance(result,tuple) and result[0]=="game_validation":
                _,report,dest=result
                counts=report["summary"]
                summary=self.t("validation_done",passed=counts["pass"],warnings=counts["warn"],failed=counts["fail"],skipped=counts["skip"],path=dest)
                self.status.set(summary);messagebox.showinfo("VH Studio Art",summary)
            elif isinstance(result,tuple) and result[0]=="registry_synced":
                report=result[1]
                try:
                    self.set_registry_snapshot(report)
                    self.status.set(self.t("registry_sync_done",total=len(report["rows"]),registered=report["counts"].get("registered_canvas",0),orphan=report["counts"].get("orphan_candidate",0)))
                except Exception as e:self.error(e)
            elif isinstance(result,tuple) and result[0]=="gate_audit":
                _,report,dest=result
                try:self.set_registry_snapshot(report)
                except Exception as e:self.error(e)
                counts=report["counts"]
                summary=self.t("gate_scan_done",total=len(report["rows"]),registered=counts.get("registered_canvas",0),orphan=counts.get("orphan_candidate",0),noncanvas=counts.get("registered_non_canvas",0),conflicts=counts.get("base_conflict",0)+counts.get("identity_conflict",0),path=dest)
                self.status.set(summary);messagebox.showinfo("VH Studio Art",summary)
            elif isinstance(result,tuple) and result[0]=="thumbnails":
                self.status.set(self.t("library_hint"));self.display_thumbnails(result[1])
            else:
                self.availability={};self.availability_roots=()
                self.mod_index={};self.mod_root=None
                self.render();self.status.set(self.t("library_done",count=result))
        else:
            if self.direct_status is not None:
                self.direct_status.set(self.t("editor_error",error=str(result)));self.direct_status=None
            self.mod_index={};self.mod_root=None;self.render()
            self.status.set(self.t("library_hint"));self.error(result)
        self.parent.after(100,self.poll)
