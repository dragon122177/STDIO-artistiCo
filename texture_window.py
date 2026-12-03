"""Texture browser: explicit bundle/texture selection, no live writes."""
import tkinter as tk
from tkinter import ttk,filedialog,messagebox
from pathlib import Path
import queue,threading
from core.resources.asset_reader import roots,set_roots,locate,inspect,decode
from core.catalog.library import safe_output
from core.resources.bundle_writer import snapshot,digest,export_copy,export_image_copy,replacement_image
from core.imaging.pendulum_art import eligible,to_canonical,to_native,CANONICAL
from core.overframes.registration import load_registry,resolve_card
from tkinter import simpledialog
from accessory_editor import AccessoryEditor
from core.transactions.collection_export import forbidden_roots

class TextureWindow:
    def __init__(self,parent,t,repo,row,open_editor,on_close):
        self.t,self.repo,self.row,self.open_editor,self.on_close=t,repo,row,open_editor,on_close
        self.win=tk.Toplevel(parent);self.win.title(t("textures")+" · "+row["name"])
        self.win.geometry("850x660");self.win.minsize(660,500)
        self.win.transient(parent.winfo_toplevel());self.win.grab_set()
        self.win.protocol("WM_DELETE_WINDOW",self.close)
        self.busy=False;self.events=queue.Queue();self.image=None;self.photo=None;self.path=None;self.items=[];self.source_hash=None;self.selected_item=None
        outer=ttk.Frame(self.win,padding=12);outer.pack(fill="both",expand=True)
        refs=[x.strip() for x in row["bundle"].split(",") if x.strip()]
        self.bundle=tk.StringVar(value=refs[0] if refs else "")
        self.status=tk.StringVar(value=t("texture_hint"))
        toolbar=ttk.Frame(outer);toolbar.pack(fill="x")
        self.bundle_box=ttk.Combobox(toolbar,values=refs,textvariable=self.bundle,state="readonly",width=14);self.bundle_box.pack(side="left")
        self.bundle_box.bind("<<ComboboxSelected>>",lambda _:self.load())
        ttk.Button(toolbar,text=t("read_textures"),command=self.load).pack(side="left",padx=5)
        ttk.Label(outer,textvariable=self.status,wraplength=780).pack(anchor="w",pady=8)
        body=ttk.Frame(outer);body.pack(fill="both",expand=True)
        self.list=tk.Listbox(body,width=34,exportselection=False);self.list.pack(side="left",fill="y")
        self.list.bind("<<ListboxSelect>>",self.select)
        self.preview=ttk.Label(body,anchor="center");self.preview.pack(side="left",fill="both",expand=True)
        bar=ttk.Frame(outer);bar.pack(fill="x",pady=8)
        ttk.Button(bar,text=t("export_texture"),command=self.export).pack(side="left")
        ttk.Button(bar,text=t("replace_texture"),command=self.replace_texture).pack(side="left",padx=5)
        ttk.Button(bar,text=t("native_editor"),command=self.edit_native).pack(side="left",padx=5)
        if row.get("card"):
            pendulum=ttk.Frame(outer);pendulum.pack(fill="x")
            ttk.Button(pendulum,text=t("pendulum_export"),command=self.export_pendulum).pack(side="left",padx=5)
            ttk.Button(pendulum,text=t("pendulum_import"),command=self.import_pendulum).pack(side="left",padx=5)
        if row.get("card"):
            ttk.Button(bar,text=t("use_texture"),command=self.use).pack(side="left",padx=8)
            ttk.Button(bar,text=t("resolve_identity"),command=self.resolve_identity).pack(side="left",padx=5)
        ttk.Button(bar,text=t("close_preview"),command=self.close).pack(side="right")
        self.win.after(100,self.poll)
        self.load()
    def job(self,kind,fn):
        if self.busy:return
        self.busy=True;self.bundle_box.configure(state="disabled");self.list.configure(state="disabled");self.status.set(self.t("reading_texture"))
        def work():
            try:self.events.put((kind,fn()))
            except Exception as e:self.events.put(("error",str(e)))
        threading.Thread(target=work,daemon=True).start()
    def load(self):
        if self.busy:return
        identifier=self.bundle.get()
        self.image=None;self.photo=None;self.items=[];self.selected_item=None;self.path=None;self.source_hash=None;self.list.delete(0,"end");self.preview.configure(image="",text="")
        def work():
            path=locate(identifier,roots())
            before=digest(snapshot(path))
            items=inspect(path)
            if digest(snapshot(path))!=before:raise ValueError("Source changed; reload the bundle.")
            return path,items,before
        self.job("list",work)
    def select(self,event=None):
        if self.busy or not self.list.curselection():return
        item=self.items[self.list.curselection()[0]]
        self.image=None;self.photo=None;self.preview.configure(image="",text="")
        self.selected_item=item
        def work():
            if digest(snapshot(self.path))!=self.source_hash:raise ValueError("Source changed; reload the bundle.")
            image=decode(self.path,item)
            if digest(snapshot(self.path))!=self.source_hash:raise ValueError("Source changed during decode.")
            return image
        self.job("image",work)
    def poll(self):
        try:kind,value=self.events.get_nowait()
        except queue.Empty:
            self.win.after(100,self.poll);return
        self.busy=False;self.bundle_box.configure(state="readonly");self.list.configure(state="normal")
        if kind=="error":self.status.set(value)
        elif kind=="list":
            self.path,self.items,self.source_hash=value
            for item in self.items:self.list.insert("end",f'{item["name"]} · {item["width"]}×{item["height"]}')
            self.status.set(self.t("texture_hint"))
            if len(self.items)==1:self.list.selection_set(0);self.select()
        elif kind=="image":
            from PIL import ImageTk
            self.image=value
            thumb=value.copy();thumb.thumbnail((480,460))
            self.photo=ImageTk.PhotoImage(thumb);self.preview.configure(image=self.photo)
            self.status.set(f"{value.width} × {value.height} · RGBA")
        elif kind=="exported":self.status.set(self.t("export_done",path=str(value)))
        elif kind=="identity":
            card,registered=value
            if messagebox.askyesno("VH Studio Art",self.t("identity_confirm",art=card["artId"],base=card["overframeBaseId"],state=self.t("identity_registered" if registered else "identity_new")),parent=self.win):
                self.row={**self.row,"card":{**card,"cardType":self.row["card"].get("cardType","")}}
                self.use();return
        self.win.after(100,self.poll)
    def resolve_identity(self):
        if self.busy or self.image is None or self.selected_item is None or not self.row.get("card"):return
        if self.path.name.lower()!=self.row["card"]["bundle"].lower():return
        identifier=simpledialog.askstring("VH Studio Art",self.t("gate_id_prompt"),parent=self.win,initialvalue="")
        if identifier is None:return
        identifier=identifier.strip().lower() or None
        selected=dict(self.selected_item)
        card=dict(self.row["card"])
        def work():
            if digest(snapshot(self.path))!=self.source_hash:raise ValueError("Resource changed; reload first.")
            _,pairs=load_registry(roots(),identifier)
            return resolve_card(card,selected,pairs)
        self.job("identity",work)
    def edit_native(self):
        if not self.busy and self.image is not None and self.selected_item is not None:AccessoryEditor(self)
    def replace_texture(self):
        if self.busy or self.image is None or self.selected_item is None:return
        replacement=filedialog.askopenfilename(parent=self.win,filetypes=[("Images","*.png *.jpg *.jpeg *.webp")])
        if not replacement:return
        if not messagebox.askyesno("VH Studio Art",self.t("replace_warning",width=self.image.width,height=self.image.height),parent=self.win):return
        destination=filedialog.asksaveasfilename(parent=self.win,defaultextension=".zip",filetypes=[("ZIP","*.zip")],initialfile=self.path.name+"-modified.zip")
        if not destination:return
        self.job("exported",lambda:export_copy(self.path,self.selected_item,replacement,destination,self.source_hash,[self.repo,*forbidden_roots(roots())]))
    def pendulum_ready(self):
        if self.busy or self.image is None or self.selected_item is None:return False
        if not eligible(self.row.get("card"),self.selected_item):
            messagebox.showinfo("VH Studio Art",self.t("pendulum_required"),parent=self.win);return False
        return True

    def export_pendulum(self):
        if not self.pendulum_ready():return
        path=filedialog.asksaveasfilename(parent=self.win,defaultextension=".png",filetypes=[("PNG","*.png")],initialfile=self.path.name+"-pendulum.png")
        if not path:return
        try:
            from core.transactions.collection_export import checked_destination
            dest=checked_destination(path,[self.repo,*forbidden_roots(roots())])
            if dest.suffix.lower()!=".png":raise ValueError("PNG extension required.")
            image=to_canonical(self.image)
            safe_output(dest,lambda stream:image.save(stream,format="PNG"))
            self.status.set(self.t("export_done",path=str(dest)))
        except Exception as e:messagebox.showerror("VH Studio Art",str(e),parent=self.win)

    def import_pendulum(self):
        if not self.pendulum_ready():return
        path=filedialog.askopenfilename(parent=self.win,filetypes=[("Images","*.png *.jpg *.jpeg *.webp")])
        if not path:return
        try:image=to_native(replacement_image(path,CANONICAL))
        except Exception as e:messagebox.showerror("VH Studio Art",str(e),parent=self.win);return
        if not messagebox.askyesno("VH Studio Art",self.t("pendulum_confirm"),parent=self.win):return
        dest=filedialog.asksaveasfilename(parent=self.win,defaultextension=".zip",filetypes=[("ZIP","*.zip")],initialfile=self.path.name+"-pendulum.zip")
        if not dest:return
        self.job("exported",lambda:export_image_copy(self.path,self.selected_item,image,dest,self.source_hash,[self.repo,*forbidden_roots(roots())]))

    def export(self):
        if self.busy or self.image is None:return
        path=filedialog.asksaveasfilename(parent=self.win,defaultextension=".png",filetypes=[("PNG","*.png")],initialfile=self.path.name+".png")
        if not path:return
        try:
            dest=Path(path).resolve()
            if dest.suffix.lower()!=".png" or self.repo in dest.parents or any(p.resolve() in dest.parents for p in forbidden_roots(roots())):raise ValueError(self.t("outside_repo"))
            safe_output(dest,lambda f:self.image.save(f,format="PNG"))
            self.status.set(self.t("export_done",path=str(dest)))
        except Exception as e:messagebox.showerror("VH Studio Art",str(e),parent=self.win)
    def use(self):
        if self.busy or self.image is None:return
        im=self.image;card=self.row["card"]
        self.close();self.open_editor(card,im,auto_frame=True)
    def close(self):
        if self.busy:return
        self.win.grab_release();self.win.destroy();self.on_close()
