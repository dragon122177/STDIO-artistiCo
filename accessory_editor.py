"""Modal native texture editor. Preview at reduced size; export at native size."""
import tkinter as tk
from tkinter import ttk,filedialog,messagebox
from pathlib import Path
from core.imaging.compositor import load_image
from core.imaging.accessory_art import Adjust,render,preview
from core.resources.bundle_writer import export_image_copy
from core.transactions.collection_export import forbidden_roots,checked_destination
from core.resources.asset_reader import roots
from core.catalog.library import safe_output

class AccessoryEditor:
    def __init__(self,browser):
        self.browser,self.t=browser,browser.t
        self.original=browser.image
        self.art=self.original
        self.win=tk.Toplevel(browser.win);self.win.title(self.t("native_editor"));self.win.geometry("900x640")
        self.win.transient(browser.win);self.win.grab_set();self.win.protocol("WM_DELETE_WINDOW",self.close)
        self.pending=None;self.photo=None
        self.fit=tk.StringVar(value="fill");self.scale=tk.DoubleVar(value=100)
        self.x=tk.DoubleVar(value=0);self.y=tk.DoubleVar(value=0)
        self.rotation=tk.StringVar(value="0");self.mirror=tk.BooleanVar(value=False);self.alpha=tk.BooleanVar(value=False)
        self.status=tk.StringVar(value=f"{self.original.width} × {self.original.height} · RGBA")
        outer=ttk.Frame(self.win,padding=12);outer.pack(fill="both",expand=True)
        left=ttk.Frame(outer,width=280);left.pack(side="left",fill="y",padx=(0,12))
        right=ttk.Frame(outer);right.pack(side="left",fill="both",expand=True)
        self.canvas=ttk.Label(right,anchor="center");self.canvas.pack(fill="both",expand=True)
        ttk.Button(left,text=self.t("pick_picture"),command=self.pick).pack(fill="x")
        for key,value in (("fit_picture","fit"),("fill_picture","fill"),("native_stretch","stretch")):
            ttk.Radiobutton(left,text=self.t(key),value=value,variable=self.fit,command=self.schedule).pack(anchor="w")
        ttk.Button(left,text=self.t("center_picture"),command=self.center).pack(fill="x",pady=4)
        for key,var,lo,hi in (("scale",self.scale,10,400),("offset_x",self.x,-100,100),("offset_y",self.y,-100,100)):
            ttk.Label(left,text=self.t(key)).pack(anchor="w")
            tk.Scale(left,from_=lo,to=hi,orient="horizontal",variable=var,command=lambda _:self.schedule(),highlightthickness=0).pack(fill="x")
        ttk.Label(left,text=self.t("native_rotate")).pack(anchor="w")
        combo=ttk.Combobox(left,textvariable=self.rotation,values=("0","90","180","270"),state="readonly")
        combo.pack(fill="x");combo.bind("<<ComboboxSelected>>",lambda _:self.schedule())
        ttk.Checkbutton(left,text=self.t("native_mirror"),variable=self.mirror,command=self.schedule).pack(anchor="w")
        ttk.Checkbutton(left,text=self.t("native_alpha"),variable=self.alpha,command=self.schedule).pack(anchor="w")
        ttk.Button(left,text=self.t("native_reset"),command=self.reset).pack(fill="x",pady=5)
        ttk.Button(left,text=self.t("export_png"),command=lambda:self.export(False)).pack(fill="x",pady=3)
        ttk.Button(left,text=self.t("export_zip"),command=lambda:self.export(True)).pack(fill="x",pady=3)
        ttk.Label(right,textvariable=self.status,wraplength=550).pack(anchor="w",pady=5)
        self.schedule()
    def options(self):
        return Adjust(self.fit.get(),self.scale.get()/100,self.x.get()/100,self.y.get()/100,int(self.rotation.get()),self.mirror.get(),self.alpha.get())
    def center(self):
        self.x.set(0);self.y.set(0);self.schedule()
    def reset(self):
        self.art=self.original;self.fit.set("fill");self.scale.set(100);self.rotation.set("0");self.mirror.set(False);self.alpha.set(False);self.center()
    def pick(self):
        p=filedialog.askopenfilename(parent=self.win,filetypes=[("Images","*.png *.jpg *.jpeg *.webp")])
        if p:
            try:self.art=load_image(p);self.schedule()
            except Exception as e:self.status.set(str(e))
    def schedule(self):
        if self.pending is not None:self.win.after_cancel(self.pending)
        self.pending=self.win.after(80,self.show)
    def show(self):
        from PIL import ImageTk
        self.pending=None
        try:
            self.photo=ImageTk.PhotoImage(preview(self.original,self.art,self.options()))
            self.canvas.configure(image=self.photo)
        except Exception as e:self.status.set(str(e))
    def export(self,bundle):
        suffix=".zip" if bundle else ".png"
        p=filedialog.asksaveasfilename(parent=self.win,defaultextension=suffix,initialfile=self.browser.path.name+"-edited"+suffix,filetypes=[(suffix,"*"+suffix)])
        if not p:return
        try:
            blocked=[self.browser.repo,*forbidden_roots(roots())]
            dest=checked_destination(p,blocked)
            if dest.suffix.lower()!=suffix:raise ValueError("Unexpected output extension.")
            original,art,options=self.original,self.art,self.options()
            source=self.browser.path;selection=dict(self.browser.selected_item);expected=self.browser.source_hash
            def work():
                result=render(original,art,options)
                if bundle:return export_image_copy(source,selection,result,dest,expected,blocked)
                safe_output(dest,lambda stream:result.save(stream,format="PNG"))
                return dest
            self.close();self.browser.job("exported",work)
        except Exception as e:self.status.set(str(e))
    def close(self):
        if self.pending is not None:self.win.after_cancel(self.pending)
        self.win.destroy();self.browser.win.grab_set()
