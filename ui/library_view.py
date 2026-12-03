"""Library filtering, pagination and thumbnail display.
Methods operate on the shared Workspace instance; no independent state.
"""
import tkinter as tk
from tkinter import ttk, messagebox
from core.resources.asset_reader import roots
from tkinter import simpledialog
from core.resources.resource_availability import row_status
from core.resources.thumbnails import page_thumbnails
from visual_library import PAGE_SIZE
from core.catalog.library_tracking import modification_status, card_type
from core.overframes.registry_sync import FILTERS, status_for, matches
from core.catalog.library_order import MODES,ordered_rows

class LibraryView:
    def thumbnail_page(self,category):
        if not self.ready():return
        rows=list(self.views.get(category,[]))
        if not rows:return
        selected=self.tables[category].selection()
        if selected:rows=[rows[int(i)] for i in selected]
        elif len(rows)>24:
            start=simpledialog.askinteger("VH Studio Art",self.t("thumbnail_start",count=len(rows)),initialvalue=1,minvalue=1,maxvalue=len(rows),parent=self.parent.winfo_toplevel())
            if start is None:return
            rows=rows[start-1:start-1+24]
        locations=roots()
        self.job(lambda:("thumbnails",page_thumbnails(self.lib,rows,locations)))

    def display_thumbnails(self,items):
        from PIL import ImageTk
        win=tk.Toplevel(self.parent);win.title(self.t("thumbnail_page"));win.geometry("850x650")
        win.transient(self.parent.winfo_toplevel());win.grab_set()
        canvas=tk.Canvas(win,highlightthickness=0)
        scroll=ttk.Scrollbar(win,orient="vertical",command=canvas.yview)
        scroll.pack(side="right",fill="y");canvas.pack(side="left",fill="both",expand=True)
        canvas.configure(yscrollcommand=scroll.set)
        pane=ttk.Frame(canvas,padding=10);canvas.create_window(0,0,window=pane,anchor="nw")
        pane.bind("<Configure>",lambda _:canvas.configure(scrollregion=canvas.bbox("all")))
        win.photos=[]
        for i,(row,image,error) in enumerate(items):
            cell=ttk.Frame(pane,padding=6);cell.grid(row=i//5,column=i%5,sticky="n")
            if image is not None:
                photo=ImageTk.PhotoImage(image);win.photos.append(photo)
                ttk.Label(cell,image=photo).pack()
            else:ttk.Label(cell,text=self.t("thumbnail_unavailable"),wraplength=140,width=18).pack(pady=35)
            ttk.Label(cell,text=row["name"],wraplength=140).pack()
            ttk.Label(cell,text=row["id"]).pack()
        ttk.Label(pane,text=self.t("thumbnail_hint"),wraplength=780).grid(row=(len(items)+4)//5,column=0,columnspan=5,pady=8)

    def schedule_search(self):
        self.page=0
        if self.render_pending is not None:self.parent.after_cancel(self.render_pending)
        self.render_pending=self.parent.after(160,self.render)

    def reset_filters(self):
        if not self.ready():return
        self.query.set("")
        self.favorite_only.set(False)
        for choice in (self.type_choice,self.mod_choice,self.availability_choice,self.registry_choice,self.sort_choice):
            choice.current(0)
        self.schedule_search()

    def move_page(self,delta):
        self.page=max(0,self.page+delta);self.render()

    def switch_view(self):
        self.page=0;self.render()

    def render(self):
        self.render_pending=None
        category=self.categories[self.tabs.index("current")]
        tree=self.tables[category]
        visual=category in self.galleries and self.gallery_enabled.get()
        self.page_size=PAGE_SIZE if visual else 400
        if category in self.galleries:
            gallery=self.galleries[category]
            if visual:
                self.list_areas[category].pack_forget()
                gallery.frame.pack(fill="both",expand=True)
            else:
                gallery.frame.pack_forget()
                self.list_areas[category].pack(fill="both",expand=True)
        if category in self.card_previews:self.card_previews[category].clear()
        tree.delete(*tree.get_children())
        term=self.query.get().strip().casefold()
        rows=self.lib.rows(category) if self.lib else []
        types={}
        if self.lib and category in ("cards","overframes"):
            types={(c["cardId"],c["bundle"]):c.get("cardType","") for c in self.lib.state.get("database_catalog",{}).get("cards",[])}
        current_type=self.type_choice.get()
        type_values=[self.t("all_card_types"),*sorted({card_type(r,types) for r in rows if card_type(r,types)}),self.t("unknown_card_type")] if category in ("cards","overframes") else [self.t("all_card_types")]
        self.type_choice.configure(values=type_values)
        self.type_choice.set(current_type if current_type in type_values else type_values[0])
        selected_type=self.type_choice.current()
        locations=roots()
        if self.registry_snapshot is not None and not self.registry_snapshot.valid_for(locations):
            self.registry_snapshot=None;self.registry_choice.current(0)
        mod_index=self.mod_index if locations and self.mod_root==str(locations[0].resolve()) else {}
        for r in rows:
            r["registry"]=status_for(r,self.registry_snapshot)
            r["favorite"]=bool(self.favorites and self.favorites.contains(r))
            r["mod"]=modification_status(r,mod_index)
            if r["mod"]=="mod_unknown" and r.get("card") and self.lib:
                historical=self.lib.state.get("legacy_history",{}).get("entries",{}).get(r["bundle"])
                if historical and historical["cardId"]==r["card"]["cardId"]:r["mod"]="mod_legacy"
        if category in ("cards","overframes") and self.registry_choice.current()>0:
            rows=[r for r in rows if matches(r["registry"],FILTERS[self.registry_choice.current()])]
        if self.favorite_only.get():rows=[r for r in rows if r["favorite"]]
        if selected_type>0:
            wanted=self.type_choice.get()
            rows=[r for r in rows if (card_type(r,types) or self.t("unknown_card_type"))==wanted]
        mod_selected=self.mod_choice.current()
        if mod_selected>0:rows=[r for r in rows if r["mod"]==self.mod_keys[mod_selected]]
        for r in rows:
            if r.get("kind"):
                r["name"]=self.t("kind_"+r["kind"])+(" · "+r["name"] if r["name"] else " "+r["id"])
        rows=[r for r in rows if not term or all(token in " ".join((r["name"],r["id"],r["bundle"])).casefold() for token in term.split())]
        active_index=self.availability if self.availability_roots==tuple(str(p) for p in roots()) else {}
        for r in rows:r["availability"]=row_status(r,active_index)
        filter_index=self.availability_choice.current()
        if filter_index>0 and category in ("cards","sleeves","accessories"):
            filter_key=("availability_all","resource_local","resource_fallback","resource_missing","resource_invalid")[filter_index]
            rows=[r for r in rows if r["availability"]==filter_key]
        rows=ordered_rows(rows,MODES[max(0,self.sort_choice.current())])
        total=len(rows)
        self.page=min(self.page,max(0,(total-1)//self.page_size))
        start=self.page*self.page_size
        rows=rows[start:start+self.page_size]
        self.page_text.set(self.t("page_count",first=start+1 if total else 0,last=start+len(rows),total=total))
        self.views[category]=rows
        for i,r in enumerate(rows):
            tree.insert("","end",iid=str(i),values=("★" if r["favorite"] else "",r["name"],r["id"],r["bundle"],self.t(r["detail"]),self.t(r["availability"]),self.t(r["mod"]),self.t(r["registry"]) if r["registry"] else ""))
        if category in self.galleries:
            self.galleries[category].reset(self.lib,rows if visual else [],locations)

    def chosen(self,category):
        selected=self.tables[category].selection()
        if not selected:
            messagebox.showinfo("VH Studio Art",self.t("choose_record"));return None
        return self.views[category][int(selected[0])]
