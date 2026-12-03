"""Connection, inspection and diagnostics.
Methods operate on the shared Workspace instance; no independent state.
"""
import tkinter as tk
from tkinter import ttk, filedialog, messagebox
from core.resources.asset_reader import roots, set_roots
from texture_window import TextureWindow
import json,queue,threading
from core.catalog.library import safe_output
from core.transactions.collection_export import checked_destination, forbidden_roots
from core.resources.game_discovery import game_paths, profile_candidates, saved_resource_roots, is_game_install
from core.catalog.game_catalog import update_library
from core.resources.resource_availability import scan_refs
from core.resources.game_validation import diagnostic

class ResourceActions:
    def validate_game(self):
        if not self.ready():return
        try:
            locations=roots()
            selected=[]
            if self.categories[self.tabs.index("current")]=="cards":
                selected=[self.views["cards"][int(i)] for i in self.tables["cards"].selection()]
            cards=[dict(r["card"]) for r in selected if r.get("card") and not r.get("package")]
            if len(cards)>3:raise ValueError(self.t("validation_max_cards"))
            if not messagebox.askyesno("VH Studio Art",self.t("validation_confirm",count=len(cards))):return
            identifier=self.direct_gate() if locations else ""
            if identifier is None:return
            filename=filedialog.asksaveasfilename(defaultextension=".json",initialfile="VH-Studio-Art-validation.json",filetypes=[("JSON","*.json")])
            if not filename:return
            dest=checked_destination(filename,[self.root,self.lib.root,*forbidden_roots(locations)])
            if dest.suffix.lower()!=".json":raise ValueError("JSON extension required.")
            store=self.lib.root/"transactions"
            def work():
                report=diagnostic(locations,store,self.root/"frames",cards,identifier or None)
                safe_output(dest,lambda stream:stream.write(json.dumps(report,ensure_ascii=False,indent=2).encode("utf-8")))
                return ("game_validation",report,str(dest))
            self.job(work)
        except Exception as e:self.error(e)

    def auto_connect_game(self):
        if not self.ready():return
        self.root_status.set(self.t("game_detecting"))
        def work():
            try:
                saved=saved_resource_roots(roots())
                if saved:return ("auto_saved_roots",saved)
                return ("auto_profiles",profile_candidates(game_paths()))
            except Exception as exc:return ("auto_discovery_error",str(exc))
        self.job(work)

    def detect_game(self):
        if not self.ready():return
        self.job(lambda:("profiles",profile_candidates(game_paths())))

    def use_game_roots(self,primary,secondary=None):
        set_roots(primary,secondary)
        self.registry_snapshot=None;self.registry_choice.current(0)
        self.availability={};self.availability_roots=()
        self.mod_index={};self.mod_root=None
        self.root_status.set(self.t("resource_connected"))
        self.render()
        if not (self.lib.state.get("cards") or self.lib.state.get("database_catalog",{}).get("cards")):
            self.load_game_cards()
        else:
            self.status.set(self.t("game_catalog_cached"))

    def load_game_cards(self,fast=True,overrides=None):
        if not self.ready():return
        locations=roots()
        if not locations:return
        self.catalog_progress=queue.Queue()
        self.catalog_cancel=threading.Event()
        progress=self.catalog_progress;cancel=self.catalog_cancel
        def report(*event):
            if cancel.is_set():raise InterruptedError("Catalog scan cancelled.")
            progress.put(event)
        def work():
            try:return ("extracted",update_library(self.lib,locations,overrides,progress=report,fast=fast))
            except InterruptedError:return ("auto_catalog_cancelled",)
            except Exception as exc:return ("auto_catalog_error",str(exc))
        self.job(work)
        self.status.set(self.t("game_catalog_loading"))
        self.catalog_bar.configure(mode="indeterminate");self.catalog_bar.start(12)
        self.catalog_cancel_button.configure(state="normal")

    def cancel_catalog_scan(self):
        cancel=getattr(self,"catalog_cancel",None)
        if cancel is not None:
            cancel.set();self.catalog_cancel_button.configure(state="disabled")
            self.status.set(self.t("scan_cancelling"))

    def finish_auto_profiles(self,profiles):
        if not profiles:
            self.root_status.set(self.t("resource_disconnected"))
            self.status.set(self.t("no_profiles"));return
        if len(profiles)==1:
            item=profiles[0]
            self.use_game_roots(item["primary"],item["fallback"])
        else:
            if not saved_resource_roots(roots()):self.root_status.set(self.t("resource_disconnected"))
            self.select_profile(profiles)

    def select_profile(self,profiles):
        if not profiles:
            messagebox.showinfo("VH Studio Art",self.t("no_profiles"));return
        win=tk.Toplevel(self.parent);win.title(self.t("detect_game"));win.geometry("800x340")
        win.transient(self.parent.winfo_toplevel());win.grab_set()
        self.profile_selection_open=True
        def close():
            self.profile_selection_open=False
            win.destroy()
        win.protocol("WM_DELETE_WINDOW",close)
        pane=ttk.Frame(win,padding=12);pane.pack(fill="both",expand=True)
        ttk.Label(pane,text=self.t("choose_profile")).pack(anchor="w")
        listing=tk.Listbox(pane,exportselection=False);listing.pack(fill="both",expand=True,pady=8)
        for item in profiles:listing.insert("end",str(item["primary"]))
        def choose():
            selected=listing.curselection()
            if not selected:return
            item=profiles[selected[0]]
            try:
                close()
                self.use_game_roots(item["primary"],item["fallback"])
            except Exception as e:self.error(e)
        ttk.Button(pane,text=self.t("connect_resources"),command=choose).pack(anchor="e")

    def check_availability(self):
        if not self.ready():return
        locations=roots()
        if not locations:
            messagebox.showinfo("VH Studio Art",self.t("resource_disconnected"));return
        rows=[r for c in ("cards","sleeves","accessories") for r in self.lib.rows(c)]
        self.job(lambda:("availability",tuple(str(p) for p in locations),scan_refs(rows,locations)))

    def connect(self):
        if not self.ready():return
        primary=filedialog.askdirectory(title=self.t("game_or_resource_folder"))
        if not primary:return
        if is_game_install(primary):
            try:self.finish_auto_profiles(profile_candidates([primary]))
            except Exception as e:self.error(e)
            return
        secondary=None
        if messagebox.askyesno("VH Studio Art",self.t("secondary_question")):
            secondary=filedialog.askdirectory(title=self.t("secondary_root")) or None
        try:
            self.use_game_roots(primary,secondary)
        except Exception as e:self.error(e)

    def preview(self,category):
        if not self.ready():return
        row=self.chosen(category)
        if not row or row.get("package") and not row.get("card"):return
        self.open_texture(row)

    def open_texture(self,row):
        if not roots():
            messagebox.showinfo("VH Studio Art",self.t("resource_disconnected"));return
        if not row["bundle"]:
            messagebox.showinfo("VH Studio Art",self.t("no_texture_reference"));return
        self.texture_open=True
        try:TextureWindow(self.parent,self.t,self.root,row,self.open_editor,self.texture_closed)
        except Exception as e:self.texture_open=False;self.error(e)

    def texture_closed(self):
        self.texture_open=False
