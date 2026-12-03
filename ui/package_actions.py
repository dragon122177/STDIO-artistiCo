"""Package import, export and collection actions.
Methods operate on the shared Workspace instance; no independent state.
"""
from pathlib import Path
from tkinter import filedialog, messagebox
from core.catalog.library import copy_new, selected_overframe, load_applied
from core.imaging.compositor import available
from core.resources.asset_reader import roots
from core.transactions.collection_export import plan
from export_dialog import ExportDialog
from core.overframes.overframe_collection import collect
from core.imaging.art_stage import legacy_layers
from tkinter import simpledialog
import json
from core.catalog.library import safe_output
from core.catalog.animation_catalog import audit, bundle_id
from core.transactions.collection_export import checked_destination, forbidden_roots

class PackageActions:
    def audit_animation(self):
        if not self.ready():return
        row=self.chosen("animations")
        if not row or not row.get("package"):return
        locations=roots()
        # The local catalog is not a UnityFS bundle. Explicit file selection also
        # supports a decoded JSON export from a matching game version.
        default=locations[0]/bundle_id("manifest_tcg")[:2] if locations else None
        selected=filedialog.askopenfilename(title=self.t("dependency_catalog"),initialdir=str(default) if default and default.is_dir() else None)
        if not selected:return
        card_text=simpledialog.askstring("VH Studio Art",self.t("animation_ids_prompt"),parent=self.parent.winfo_toplevel(),initialvalue="")
        if card_text is None:return
        try:
            ids=[int(x.strip()) for x in card_text.split(",") if x.strip()]
            if any(not 1<=x<=999999 for x in ids):raise ValueError("Invalid card ID.")
            dest=filedialog.asksaveasfilename(defaultextension=".json",initialfile="animation-dependencies.json",filetypes=[("JSON","*.json")])
            if not dest:return
            dest=checked_destination(dest,[self.root,self.lib.root,*forbidden_roots(locations)])
            if dest.suffix.lower()!=".json":raise ValueError("JSON extension required.")
            source=self.lib.package_path(row["package"])
            def work():
                report=audit(source,selected,locations,ids)
                safe_output(dest,lambda stream:stream.write(json.dumps(report,indent=2,ensure_ascii=False).encode("utf-8")))
                return len(report["animations"])
            self.job(work)
        except Exception as e:self.error(e)

    def selected_overframes(self):
        rows=[self.views["overframes"][int(i)] for i in self.tables["overframes"].selection()]
        if not rows:raise ValueError(self.t("choose_record"))
        return rows

    def merge_overframes(self):
        if not self.ready():return
        try:
            rows=self.selected_overframes()
            selections=[(self.lib.package_path(r["package"]),int(r["id"])) for r in rows]
            chosen=filedialog.asksaveasfilename(defaultextension=".overframes",initialfile="VCVH Collection.overframes",filetypes=[("Overframes","*.overframes")])
            if not chosen:return
            dest=Path(chosen).resolve()
            from core.transactions.collection_export import forbidden_roots,checked_destination
            checked_destination(dest,[self.root,self.lib.root,*forbidden_roots(roots())])
            self.job(lambda:collect(selections,dest))
        except Exception as e:self.error(e)

    def update_queue_label(self):
        self.queue_label.set(self.t("export_queue",count=len(self.export_queue)))

    def add_selection(self,category):
        if not self.ready():return
        selected=self.tables[category].selection()
        if not selected:
            messagebox.showinfo("VH Studio Art",self.t("choose_record"));return
        rows=[self.views[category][int(i)] for i in selected]
        try:plan(rows)
        except Exception as e:self.error(e);return
        for row in rows:
            key=(category,row["id"],row["bundle"])
            self.export_queue[key]=row
        self.update_queue_label()
        self.status.set(self.t("queued",count=len(self.export_queue)))

    def show_export(self):
        if self.ready():ExportDialog(self)

    def import_package(self,category):
        if not self.ready():return
        if category=="overframes" and not available():
            self.error(self.t("editor_dependency"));return
        path=filedialog.askopenfilename(filetypes=[("Overframes","*.overframes")] if category=="overframes" else [("ZIP","*.zip")])
        if path:self.job(lambda:self.lib.import_package(path,category))

    def open(self,category):
        if not self.ready():return
        row=self.chosen(category)
        if not row or not row.get("card"):return
        if not available():self.error(self.t("editor_dependency"));return
        try:
            if not row["package"] and roots():
                self.open_texture(row);return
            img=load_applied(self.lib.package_path(row["package"]),int(row["id"])) if row["package"] else None
            legacy=None
            if row["package"] and row["card"].get("hasEditLayer"):
                if messagebox.askyesno("VH Studio Art",self.t("reopen_layers")):
                    legacy=legacy_layers(self.lib.package_path(row["package"]),int(row["id"]))
            self.open_editor(row["card"],img,legacy)
        except Exception as e:self.error(e)

    def export(self,category,whole):
        if not self.ready():return
        row=self.chosen(category)
        if not row:return
        p=row["package"]
        if not p:
            messagebox.showinfo("VH Studio Art",self.t("no_package"));return
        suffix=".overframes" if p["category"]=="overframes" else ".zip"
        name=p["name"] if whole else row["id"]
        name="".join(c if c.isalnum() or c in "-_ " else "_" for c in name)[:100]
        dest=filedialog.asksaveasfilename(defaultextension=suffix,filetypes=[("Package","*"+suffix)],initialfile=name+suffix)
        if not dest:return
        dest=Path(dest).resolve()
        if dest.suffix.lower()!=suffix or self.root in dest.parents or self.lib.root.resolve() in dest.parents:
            self.error(self.t("outside_repo"));return
        def work():
            src=self.lib.package_path(p)
            if whole:copy_new(src,dest)
            else:selected_overframe(src,int(row["id"]),dest)
            return len(p["items"]) if whole else 1
        self.job(work)
