"""Selection across pages/categories and explicit local export options."""
import tkinter as tk
from tkinter import ttk,filedialog,messagebox
from pathlib import Path
from core.transactions.collection_export import clean_name,plan,export_selected,forbidden_roots
from core.resources.asset_reader import roots

class ExportDialog:
    def __init__(self,workspace):
        self.ws=workspace;self.t=workspace.t
        self.win=tk.Toplevel(workspace.parent)
        self.win.title(self.t("export_selection"));self.win.geometry("680x500")
        self.win.transient(workspace.parent.winfo_toplevel());self.win.grab_set()
        pane=ttk.Frame(self.win,padding=14);pane.pack(fill="both",expand=True)
        ttk.Label(pane,text=self.t("collection_name")).pack(anchor="w")
        self.name=tk.StringVar(value="VCVH Collection")
        ttk.Entry(pane,textvariable=self.name).pack(fill="x",pady=(0,10))
        self.items=tk.Listbox(pane,selectmode="extended",exportselection=False)
        self.items.pack(fill="both",expand=True)
        bar=ttk.Frame(pane);bar.pack(fill="x",pady=8)
        ttk.Button(bar,text=self.t("remove_selected"),command=self.remove).pack(side="left")
        ttk.Button(bar,text=self.t("clear_selection"),command=self.clear).pack(side="left",padx=6)
        ttk.Label(pane,text=self.t("raw_export_hint"),wraplength=620).pack(anchor="w")
        actions=ttk.Frame(pane);actions.pack(fill="x",pady=10)
        ttk.Button(actions,text=self.t("export_zip"),command=lambda:self.export(True)).pack(side="left")
        ttk.Button(actions,text=self.t("export_folder"),command=lambda:self.export(False)).pack(side="left",padx=8)
        ttk.Button(actions,text=self.t("close_preview"),command=self.win.destroy).pack(side="right")
        self.render()
    def render(self):
        self.keys=list(self.ws.export_queue)
        self.items.delete(0,"end")
        for k in self.keys:
            r=self.ws.export_queue[k]
            self.items.insert("end",r["name"]+" · "+r["bundle"])
        self.ws.update_queue_label()
    def remove(self):
        for i in reversed(self.items.curselection()):self.ws.export_queue.pop(self.keys[i],None)
        self.render()
    def clear(self):
        self.ws.export_queue.clear();self.render()
    def export(self,as_zip):
        try:
            name=clean_name(self.name.get())
            rows=list(self.ws.export_queue.values())
            count=len(plan(rows));locations=roots()
            if not locations:raise ValueError(self.t("resource_disconnected"))
            if not messagebox.askyesno("VH Studio Art",self.t("export_confirm",count=count),parent=self.win):return
            if as_zip:
                chosen=filedialog.asksaveasfilename(parent=self.win,initialfile=name+".zip",defaultextension=".zip",filetypes=[("ZIP","*.zip")])
                if not chosen:return
                dest=Path(chosen)
            else:
                chosen=filedialog.askdirectory(parent=self.win,title=self.t("export_folder"))
                if not chosen:return
                dest=Path(chosen)/name
            blocked=[self.ws.root,self.ws.lib.root,*forbidden_roots(locations)]
            self.win.destroy()
            self.ws.job(lambda:export_selected(rows,locations[0],dest,name,as_zip,blocked))
        except Exception as e:messagebox.showerror("VH Studio Art",str(e),parent=self.win)
