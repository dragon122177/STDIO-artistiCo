"""Connection, inspection and diagnostics.
Methods operate on the shared Workspace instance; no independent state.
"""
import tkinter as tk
from tkinter import ttk, filedialog, messagebox
from core.resources.asset_reader import roots, set_roots
from texture_window import TextureWindow
import json
from core.catalog.library import safe_output
from core.transactions.collection_export import checked_destination, forbidden_roots
from core.resources.game_discovery import game_paths, profile_candidates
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

    def detect_game(self):
        if not self.ready():return
        self.job(lambda:("profiles",profile_candidates(game_paths())))

    def select_profile(self,profiles):
        if not profiles:
            messagebox.showinfo("VH Studio Art",self.t("no_profiles"));return
        win=tk.Toplevel(self.parent);win.title(self.t("detect_game"));win.geometry("800x340")
        win.transient(self.parent.winfo_toplevel());win.grab_set()
        pane=ttk.Frame(win,padding=12);pane.pack(fill="both",expand=True)
        ttk.Label(pane,text=self.t("choose_profile")).pack(anchor="w")
        listing=tk.Listbox(pane,exportselection=False);listing.pack(fill="both",expand=True,pady=8)
        for item in profiles:listing.insert("end",str(item["primary"]))
        def choose():
            selected=listing.curselection()
            if not selected:return
            item=profiles[selected[0]]
            try:
                set_roots(item["primary"],item["fallback"])
                self.registry_snapshot=None;self.registry_choice.current(0)
                self.availability={};self.availability_roots=()
                self.root_status.set(self.t("resource_connected"))
                win.destroy();self.render();self.check_availability()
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
        primary=filedialog.askdirectory(title=self.t("primary_root"))
        if not primary:return
        secondary=None
        if messagebox.askyesno("VH Studio Art",self.t("secondary_question")):
            secondary=filedialog.askdirectory(title=self.t("secondary_root")) or None
        try:
            set_roots(primary,secondary);self.availability={};self.availability_roots=()
            self.registry_snapshot=None;self.registry_choice.current(0)
            self.root_status.set(self.t("resource_connected"));self.render()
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
