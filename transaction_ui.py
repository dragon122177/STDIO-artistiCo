"""Explicit local apply/restore workflow for ordinary ZIP packages."""
from pathlib import Path
import tkinter as tk
from tkinter import ttk,filedialog,messagebox
from core.transactions.resource_transaction import preview,apply_zip,restore,list_transactions
from core.resources.asset_reader import roots
from core.transactions.restore_selection import plan as restore_plan,execute as restore_execute

def connected(ws):
    locations=roots()
    if not locations:raise ValueError(ws.t("resource_disconnected"))
    return locations[0],ws.lib.root/"transactions"

def apply_dialog(ws):
    if not ws.ready():return
    try:
        root,store=connected(ws)
        selected=filedialog.askopenfilename(filetypes=[("ZIP","*.zip")])
        if not selected:return
        # Run validation in background and ask for a second confirmation in UI.
        ws.job(lambda:("transaction_preview",selected,root,store,preview(selected,root)))
    except Exception as e:ws.error(e)

def confirm_apply(ws,result):
    _,package,root,store,report=result
    if not messagebox.askyesno("VH Studio Art",ws.t("apply_confirm",count=report["count"],root=report["root"])):
        ws.status.set(ws.t("library_hint"));return
    ws.job(lambda:apply_zip(package,root,store,report["package_hash"])[1])

def restore_dialog(ws):
    if not ws.ready():return
    try:
        root,store=connected(ws)
        rows=list_transactions(store,root)
        if not rows:
            messagebox.showinfo("VH Studio Art",ws.t("no_transactions"));return
        win=tk.Toplevel(ws.parent);win.title(ws.t("restore_transaction"))
        win.geometry("740x360");win.transient(ws.parent.winfo_toplevel());win.grab_set()
        box=ttk.Frame(win,padding=12);box.pack(fill="both",expand=True)
        ttk.Label(box,text=ws.t("restore_hint"),wraplength=690).pack(anchor="w",pady=(0,8))
        tree=ttk.Treeview(box,columns=("id","count","state","label"),show="headings",selectmode="extended")
        for key,label,width in (("id","transaction_id",260),("count","bundle_count",85),("state","status",125),("label","asset_name",190)):
            tree.heading(key,text=ws.t(label));tree.column(key,width=width)
        tree.pack(fill="both",expand=True)
        for i,row in enumerate(rows):tree.insert("","end",iid=str(i),values=(row["id"],row["count"],row["state"],row["label"]))
        def choose():
            selected=tree.selection()
            if not selected:return
            if len(selected)!=1:
                messagebox.showinfo("VH Studio Art",ws.t("restore_one_hint"),parent=win);return
            row=rows[int(selected[0])]
            if not messagebox.askyesno("VH Studio Art",ws.t("restore_confirm",count=row["count"],root=str(root)),parent=win):return
            win.destroy();ws.job(lambda:restore(root,store,row["id"]))
        def batch():
            selected=tree.selection()
            if not selected:return
            ids=[rows[int(i)]["id"] for i in selected]
            win.destroy()
            ws.job(lambda:("restore_preview",restore_plan(root,store,operations=ids)))
        ttk.Button(box,text=ws.t("restore_transaction"),command=choose).pack(side="right",pady=8)
        ttk.Button(box,text=ws.t("restore_batch"),command=batch).pack(side="right",padx=6,pady=8)
    except Exception as e:ws.error(e)


def overframe_dialog(ws):
    from tkinter import simpledialog
    from core.overframes.overframe_apply import prepare
    if not ws.ready():return
    try:
        root,store=connected(ws)
        package=filedialog.askopenfilename(filetypes=[("Overframes","*.overframes")])
        if not package:return
        identifier=simpledialog.askstring("VH Studio Art",ws.t("gate_id_prompt"),parent=ws.parent.winfo_toplevel(),initialvalue="")
        if identifier is None:return
        identifier=identifier.strip().lower() or None
        ws.job(lambda:("overframe_preview",store,prepare(package,root,identifier)))
    except Exception as e:ws.error(e)

def confirm_overframe(ws,result):
    from core.overframes.overframe_apply import apply_report
    _,store,report=result
    if not messagebox.askyesno("VH Studio Art",ws.t("overframe_apply_confirm",count=report["count"],added=report["added"],existing=report["existing"],gate=report["gate"],root=report["root"])):
        ws.status.set(ws.t("library_hint"));return
    ws.job(lambda:apply_report(report,store)[1])


def restore_selected(ws,category):
    if not ws.ready():return
    try:
        root,store=connected(ws)
        rows=[ws.views[category][int(i)] for i in ws.tables[category].selection()]
        if not rows or any(r.get("package") for r in rows):raise ValueError(ws.t("restore_select_live"))
        refs={ref.strip().lower() for row in rows for ref in row["bundle"].split(",") if ref.strip()}
        ws.job(lambda:("restore_preview",restore_plan(root,store,refs=refs)))
    except Exception as e:ws.error(e)

def confirm_restore_preview(ws,result):
    report=result[1]
    if not messagebox.askyesno("VH Studio Art",ws.t("restore_selection_confirm",count=report["count"],root=report["root"])):
        ws.status.set(ws.t("library_hint"));return
    ws.job(lambda:restore_execute(report)[1])
