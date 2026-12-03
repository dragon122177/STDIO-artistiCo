"""Review recovery candidates without preselecting any writes."""
import tkinter as tk
from tkinter import ttk,messagebox
from core.transactions.patch_recovery import ELIGIBLE,scan,prepare_recovery,apply_recovery
from transaction_ui import connected

def start(ws):
    if not ws.ready():return
    try:
        rows=ws.selected_overframes()
        root,store=connected(ws)
        gate=ws.direct_gate()
        if gate is None:return
        ws.job(lambda:("patch_scan",scan(ws.lib,root,store,rows,gate or None)))
    except Exception as e:ws.error(e)

def review(ws,report):
    win=tk.Toplevel(ws.parent);win.title(ws.t("patch_recovery"));win.geometry("850x500")
    win.transient(ws.parent.winfo_toplevel());win.grab_set()
    pane=ttk.Frame(win,padding=12);pane.pack(fill="both",expand=True)
    ttk.Label(pane,text=ws.t("patch_review_hint"),wraplength=810).pack(anchor="w",pady=(0,8))
    area=ttk.Frame(pane);area.pack(fill="both",expand=True)
    tree=ttk.Treeview(area,columns=("name","id","status"),show="headings",selectmode="extended")
    for key,label,width in (("name","asset_name",340),("id","id",90),("status","status",340)):
        tree.heading(key,text=ws.t(label));tree.column(key,width=width)
    scroll=ttk.Scrollbar(area,orient="vertical",command=tree.yview);tree.configure(yscrollcommand=scroll.set)
    scroll.pack(side="right",fill="y");tree.pack(fill="both",expand=True)
    for i,item in enumerate(report["items"]):
        card=item["card"]
        tree.insert("","end",iid=str(i),values=(card["name"],card["cardId"],ws.t("patch_"+item["status"])))
    def choose():
        indices=[int(i) for i in tree.selection()]
        if not indices or any(report["items"][i]["status"] not in ELIGIBLE for i in indices):
            messagebox.showinfo("VH Studio Art",ws.t("patch_select_candidates"),parent=win);return
        if not messagebox.askyesno("VH Studio Art",ws.t("patch_candidate_warning"),parent=win):return
        win.destroy();ws.job(lambda:("patch_prepared",report["store"],prepare_recovery(ws.lib,report,indices)))
    ttk.Button(pane,text=ws.t("patch_prepare"),command=choose).pack(anchor="e",pady=8)
    ws.status.set(ws.t("patch_review_hint"))

def confirm(ws,result):
    _,store,prepared=result
    if not messagebox.askyesno("VH Studio Art",ws.t("overframe_apply_confirm",count=prepared["count"],added=prepared["added"],existing=prepared["existing"],gate=prepared["gate"],root=prepared["root"])):
        ws.status.set(ws.t("library_hint"));return
    ws.job(lambda:("direct_applied",apply_recovery(prepared,store)))
