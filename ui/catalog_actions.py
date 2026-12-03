"""Catalog maintenance, favorites and local metadata.
Methods operate on the shared Workspace instance; no independent state.
"""
from tkinter import filedialog, messagebox
from core.catalog.library import Library
from core.resources.asset_reader import roots
from core.imaging.art_stage import legacy_layers
from tkinter import simpledialog
from core.catalog.game_catalog import update_library, refresh_types, catalog_coverage
from core.catalog.library_tracking import modification_index
from core.catalog.legacy_migration import import_history, reopen

class CatalogActions:
    def favorite_selected(self,enabled):
        if not self.ready():return
        if self.favorites is None:
            self.error(self.t("favorites_unavailable"));return
        category=self.categories[self.tabs.index("current")]
        chosen=self.tables[category].selection()
        if not chosen:
            messagebox.showinfo("VH Studio Art",self.t("choose_record"));return
        try:
            rows=[self.views[category][int(i)] for i in chosen]
            self.favorites.update(rows,enabled)
            self.render();self.status.set(self.t("favorites_saved",count=len(rows)))
        except Exception as e:self.error(e)

    def scan_modifications(self):
        if not self.ready():return
        locations=roots()
        if not locations:
            messagebox.showinfo("VH Studio Art",self.t("resource_disconnected"));return
        root=locations[0].resolve()
        self.job(lambda:("mods",str(root),modification_index(root,self.lib.root/"transactions")))

    def refresh_card_types(self):
        if not self.ready():return
        locations=roots()
        if not locations:
            messagebox.showinfo("VH Studio Art",self.t("resource_disconnected"));return
        value=simpledialog.askstring("VH Studio Art",self.t("card_data_ids"),initialvalue="",parent=self.parent.winfo_toplevel())
        if value is None:return
        try:
            ids=[v.strip().lower() for v in value.split(",") if v.strip()]
            if ids and len(ids)!=3:raise ValueError("Expected three bundle IDs.")
            self.job(lambda:("types_refreshed",refresh_types(self.lib,locations,dict(zip(("indx","name","prop"),ids)))))
        except Exception as e:self.error(e)

    def extract_cards(self):
        if not self.ready():return
        locations=roots()
        if not locations:
            messagebox.showinfo("VH Studio Art",self.t("resource_disconnected"));return
        if not messagebox.askyesno("VH Studio Art",self.t("extract_warning")):return
        override=simpledialog.askstring("VH Studio Art",self.t("card_data_ids"),initialvalue="",parent=self.parent.winfo_toplevel())
        if override is None:return
        try:
            ids=[v.strip().lower() for v in override.split(",") if v.strip()]
            if ids and len(ids)!=3:raise ValueError("Expected three bundle IDs.")
            self.job(lambda:("extracted",update_library(self.lib,locations,dict(zip(("indx","name","prop"),ids)))))
        except Exception as e:self.error(e)

    def review_alternate_art(self):
        if not self.ready():return
        locations=roots()
        if not locations:return self.error(self.t("resource_disconnected"))
        if self.categories[self.tabs.index("current")]!="cards" or len(self.tables["cards"].selection())!=1:
            return self.error(self.t("custom_select_card"))
        row=self.chosen("cards")
        if not row or row.get("package") or not row.get("card"):return
        if not messagebox.askyesno("VH Studio Art",self.t("art_review_notice")):return
        from core.catalog.art_review import review_card
        card=dict(row["card"])
        self.job(lambda:("art_review",review_card(locations,card)))

    def show_art_review(self,report):
        from tkinter import Toplevel,ttk,Canvas
        from PIL import ImageTk
        win=Toplevel(self.parent);win.title(self.t("art_review"));win.geometry("760x570")
        win.transient(self.parent.winfo_toplevel())
        pane=ttk.Frame(win,padding=10);pane.pack(fill="both",expand=True)
        title=self.t("art_review_summary",name=report["name"],art=report["art"],decoded=report["decoded"],distinct=report["distinct_pixels"])
        ttk.Label(pane,text=title,wraplength=700).pack(fill="x")
        if report["inferred_art"]:ttk.Label(pane,text=self.t("art_review_inferred"),wraplength=700).pack(fill="x")
        ttk.Label(pane,text=self.t("art_review_warning"),wraplength=700).pack(fill="x",pady=5)
        body=ttk.Frame(pane);body.pack(fill="both",expand=True)
        canvas=Canvas(body,highlightthickness=0);scroll=ttk.Scrollbar(body,orient="vertical",command=canvas.yview)
        canvas.configure(yscrollcommand=scroll.set);scroll.pack(side="right",fill="y");canvas.pack(side="left",fill="both",expand=True)
        cards=ttk.Frame(canvas);canvas.create_window((0,0),window=cards,anchor="nw")
        cards.bind("<Configure>",lambda _:canvas.configure(scrollregion=canvas.bbox("all")))
        win.photos=[]
        group={ref:i+1 for i,refs in enumerate(report["groups"]) for ref in refs}
        for index,row in enumerate(report["rows"]):
            col=ttk.LabelFrame(cards,text=row["bundle"]+(" *" if row["bundle"]==report["current_bundle"] else ""),padding=6)
            col.grid(row=index//3,column=index%3,padx=4,pady=4,sticky="n")
            if row["preview"] is not None:
                photo=ImageTk.PhotoImage(row["preview"]);win.photos.append(photo)
                ttk.Label(col,image=photo).pack()
                ttk.Label(col,text=f'{row["size"][0]} × {row["size"][1]} · '+self.t("art_review_group",group=group[row["bundle"]])).pack()
            else:ttk.Label(col,text=self.t("art_review_"+row["status"]),wraplength=170).pack()
        ttk.Button(pane,text=self.t("mask_cancel"),command=win.destroy).pack(anchor="e",pady=5)

    def export_catalog_coverage(self):
        if not self.ready():return
        locations=roots()
        if not locations:return self.error(self.t("resource_disconnected"))
        override=simpledialog.askstring("VH Studio Art",self.t("card_data_ids"),initialvalue="",parent=self.parent.winfo_toplevel())
        if override is None:return
        filename=filedialog.asksaveasfilename(defaultextension=".json",initialfile="catalog-coverage.json",filetypes=[("JSON","*.json")])
        if not filename:return
        try:
            import json
            from core.catalog.library import safe_output
            from core.transactions.collection_export import checked_destination,forbidden_roots
            dest=checked_destination(filename,[self.root,self.lib.root,*forbidden_roots(locations)])
            if dest.suffix.lower()!=".json":raise ValueError("JSON extension required.")
            ids=[v.strip().lower() for v in override.split(",") if v.strip()]
            if ids and len(ids)!=3:raise ValueError("Expected three bundle IDs.")
            def work():
                report=catalog_coverage(locations,dict(zip(("indx","name","prop"),ids)))
                safe_output(dest,lambda stream:stream.write(json.dumps(report,ensure_ascii=False,indent=2).encode("utf-8")))
                return ("catalog_coverage",report,str(dest))
            self.job(work)
        except Exception as e:self.error(e)

    def refresh_database(self):
        if self.ready():
            self.job(lambda:self.lib.refresh_database())

    def reload(self):
        if not self.ready():return
        try:
            self.lib=Library(self.lib.root);self.registry_snapshot=None;self.registry_choice.current(0);self.render()
        except Exception as e:self.error(e)

    def import_legacy(self):
        if not self.ready():return
        source=filedialog.askopenfilename(title=self.t("legacy_import"),filetypes=[("SQLite","*.db *.sqlite *.sqlite3")])
        if not source:return
        backup=None
        if messagebox.askyesno("VH Studio Art",self.t("legacy_backup_question")):
            backup=filedialog.askdirectory(title=self.t("legacy_backup_folder")) or None
        locations=roots()
        self.job(lambda:("legacy_imported",import_history(self.lib,source,self.favorites,backup,locations)))

    def reopen_legacy(self):
        if not self.ready():return
        row=self.chosen("cards")
        if not row:return
        if not messagebox.askyesno("VH Studio Art",self.t("legacy_geometry_warning")):return
        self.job(lambda:("legacy_layers",reopen(self.lib,row)))

    def recover_registrations(self):
        if not self.ready():return
        if not messagebox.askyesno("VH Studio Art",self.t("registration_warning")):return
        path=filedialog.askopenfilename(filetypes=[("SQLite","*.db *.sqlite *.sqlite3")])
        if path:self.job(lambda:self.lib.import_registrations(path))

    def import_database(self):
        if not self.ready():return
        path=filedialog.askopenfilename(filetypes=[("SQLite","*.db *.sqlite *.sqlite3")])
        if path:self.job(lambda:self.lib.import_database(path))

    def import_catalog(self):
        if not self.ready():return
        path=filedialog.askopenfilename(filetypes=[("CSV","*.csv")])
        if path:self.job(lambda:self.lib.import_catalog(path))
