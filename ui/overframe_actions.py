"""Overframe preparation and registry operations.
Methods operate on the shared Workspace instance; no independent state.
"""
from pathlib import Path
from tkinter import filedialog, messagebox
from core.resources.asset_reader import roots
from core.overframes.registration import load_registry, plan_additions
from tkinter import simpledialog
import json
from core.catalog.library import safe_output
from core.catalog.animation_catalog import audit
from core.transactions.collection_export import checked_destination, forbidden_roots
from core.overframes.direct_overframe import retain_and_prepare, prepare_saved
from core.overframes.gate_audit import audit as audit_live_gate
from core.overframes.registry_sync import RegistrySnapshot
from core.overframes.gate_control import prepare_toggle, apply_toggle, prepare_batch, apply_batch
from core.imaging.link_markers import load_card_markers
from core.overframes.prepared_identity import resolve_prepared
from core.transactions.individual_restore import prepare_restore, execute as restore_individual
from transaction_ui import connected

class OverframeActions:
    def resolve_editor_identity(self,card,callback):
        if not self.ready():return
        try:
            root,store=connected(self)
            identifier=self.direct_gate()
            if identifier is None:return
            catalog=[dict(r["card"]) for r in self.lib.rows("cards") if r.get("card") and not r.get("package")]
            self.job(lambda:("editor_identity",callback,resolve_prepared(root,card,catalog,identifier or None)))
        except Exception as e:self.error(e)

    def direct_gate(self):
        value=simpledialog.askstring("VH Studio Art",self.t("gate_id_prompt"),parent=self.parent.winfo_toplevel(),initialvalue="")
        return None if value is None else (value.strip().lower() or "")

    def apply_current(self,card,image,status):
        if not self.ready():
            messagebox.showinfo("VH Studio Art",self.t("busy"));return
        try:
            root,store=connected(self)
            gate=self.direct_gate()
            if gate is None:return
            if not messagebox.askyesno("VH Studio Art",self.t("direct_prepare_confirm")):return
            self.direct_status=status
            status.set(self.t("direct_preparing"))
            self.job(lambda:("direct_preview",store,retain_and_prepare(self.lib,card,image,root,gate or None)))
        except Exception as e:self.error(e)

    def reapply_saved(self):
        if not self.ready():return
        row=self.chosen("overframes")
        if not row or not row.get("package") or not row.get("card"):return
        try:
            root,store=connected(self)
            gate=self.direct_gate()
            if gate is None:return
            self.job(lambda:("direct_preview",store,prepare_saved(self.lib,row,root,gate or None)))
        except Exception as e:self.error(e)

    def confirm_direct(self,result):
        from core.overframes.overframe_apply import apply_report
        _,store,report=result
        self.render()
        if not messagebox.askyesno("VH Studio Art",self.t("overframe_apply_confirm",count=report["count"],added=report["added"],existing=report["existing"],gate=report["gate"],root=report["root"])):
            self.status.set(self.t("direct_cancelled"))
            if self.direct_status is not None:self.direct_status.set(self.t("direct_cancelled"));self.direct_status=None
            return
        if self.direct_status is not None:self.direct_status.set(self.t("direct_applying"))
        self.job(lambda:("direct_applied",apply_report(report,store)))

    def new_custom(self):
        if not self.ready():return
        if self.categories[self.tabs.index("current")]!="cards":
            messagebox.showinfo("VH Studio Art",self.t("custom_select_card"));return
        row=self.chosen("cards")
        if not row or not row.get("card"):return
        if row.get("package"):
            messagebox.showinfo("VH Studio Art",self.t("custom_select_card"));return
        card=dict(row["card"])
        # Retain catalog identity. Missing art/base IDs still block package export.
        self.open_editor(card,None,auto_frame=True)

    def load_link_arrows(self,card_id,callback):
        if not self.ready():return
        locations=roots()
        if not locations:
            messagebox.showinfo("VH Studio Art",self.t("resource_disconnected"));return
        value=simpledialog.askstring("VH Studio Art",self.t("card_data_ids"),parent=self.parent.winfo_toplevel(),initialvalue="")
        if value is None:return
        try:
            ids=[v.strip().lower() for v in value.split(",") if v.strip()]
            if ids and len(ids)!=3:raise ValueError("Expected three bundle IDs.")
            self.job(lambda:("link_markers",callback,load_card_markers(locations,card_id,dict(zip(("indx","name","prop"),ids)))))
        except Exception as e:self.error(e)

    def prepare_individual_restore(self):
        if not self.ready():return
        if self.categories[self.tabs.index("current")]!="cards" or len(self.tables["cards"].selection())!=1:
            messagebox.showinfo("VH Studio Art",self.t("custom_select_card"));return
        row=self.chosen("cards")
        if not row or row.get("package") or not row.get("card"):return
        try:
            root,store=connected(self)
            identifier=self.direct_gate()
            if identifier is None:return
            card=dict(row["card"])
            catalog=[dict(r["card"]) for r in self.lib.rows("cards") if r.get("card") and not r.get("package")]
            self.job(lambda:("individual_restore_preview",prepare_restore(root,store,card,catalog,identifier or None)))
        except Exception as e:self.error(e)

    def confirm_individual_restore(self,report):
        if not messagebox.askyesno("VH Studio Art",self.t("individual_restore_confirm",name=report["name"],art=report["art"],base=report["base"],width=report["size"][0],height=report["size"][1],removed=report["removed"],tx=report["source_tx"],root=report["root"])):
            self.status.set(self.t("library_hint"));return
        self.job(lambda:("individual_restored",restore_individual(report)[0]))

    def toggle_gate(self,enable):
        if not self.ready():return
        if self.categories[self.tabs.index("current")]!="cards" or len(self.tables["cards"].selection())!=1:
            messagebox.showinfo("VH Studio Art",self.t("custom_select_card"));return
        row=self.chosen("cards")
        if not row or row.get("package") or not row.get("card"):return
        try:
            root,store=connected(self)
            identifier=self.direct_gate()
            if identifier is None:return
            card=dict(row["card"])
            catalog=[dict(r["card"]) for r in self.lib.rows("cards") if not r.get("package") and r.get("card")]
            self.job(lambda:("gate_toggle_preview",store,prepare_toggle(root,card,catalog,enable,identifier or None)))
        except Exception as e:self.error(e)

    def confirm_gate_toggle(self,result):
        _,store,report=result
        if not report["changed"]:
            self.status.set(self.t("gate_no_change"));messagebox.showinfo("VH Studio Art",self.t("gate_no_change"));return
        action=self.t("gate_enable" if report["enable"] else "gate_disable")
        warning=self.t("gate_toggle_confirm",action=action,name=report["name"],art=report["art"],base=report["base"],width=report["size"][0],height=report["size"][1],gate=report["gate"],root=report["root"])
        if report["enable"] and report["base_proposed"]:warning+="\n\n"+self.t("gate_self_base")
        if not messagebox.askyesno("VH Studio Art",warning):
            self.status.set(self.t("library_hint"));return
        self.job(lambda:("gate_toggled",apply_toggle(report,store)[0]))

    def batch_gate(self,enable):
        if not self.ready():return
        try:
            if self.categories[self.tabs.index("current")]!="cards":raise ValueError(self.t("custom_select_card"))
            selected=self.tables["cards"].selection()
            rows=[self.views["cards"][int(i)] for i in selected]
            if not rows or any(r.get("package") or not r.get("card") for r in rows):
                raise ValueError(self.t("custom_select_card"))
            cards=[dict(r["card"]) for r in rows]
            root,store=connected(self)
            identifier=self.direct_gate()
            if identifier is None:return
            catalog=[dict(r["card"]) for r in self.lib.rows("cards") if not r.get("package") and r.get("card")]
            self.job(lambda:("gate_batch_preview",store,prepare_batch(root,cards,catalog,enable,identifier or None)))
        except Exception as e:self.error(e)

    def confirm_gate_batch(self,result):
        _,store,report=result
        if not report["changed"]:
            messagebox.showinfo("VH Studio Art",self.t("gate_no_change"));return
        action=self.t("gate_enable" if report["enable"] else "gate_disable")
        rows=report["rows"]
        preview="\n".join(f'{r["name"][:90]} · {r["art"]}/{r["base"]}' for r in rows)
        text=self.t("gate_batch_confirm",action=action,count=sum(r["changed"] for r in rows),gate=report["gate"],root=report["root"])
        from tkinter import scrolledtext,ttk,Toplevel
        win=Toplevel(self.parent);win.title("VH Studio Art")
        win.transient(self.parent.winfo_toplevel());win.grab_set()
        ttk.Label(win,text=text,wraplength=600).pack(fill="x",padx=10,pady=8)
        listing=scrolledtext.ScrolledText(win,width=76,height=16,wrap="word")
        listing.pack(fill="both",expand=True,padx=10);listing.insert("1.0",preview);listing.configure(state="disabled")
        bar=ttk.Frame(win);bar.pack(fill="x",padx=10,pady=8)
        def apply():
            win.destroy()
            if self.ready():self.job(lambda:("gate_toggled",apply_batch(report,store)[0]))
        ttk.Button(bar,text=self.t("mask_cancel"),command=win.destroy).pack(side="right")
        ttk.Button(bar,text=self.t("mask_apply"),command=apply).pack(side="right",padx=4)

    def sync_registry(self):
        if not self.ready():return
        try:
            root,store=connected(self)
            if not messagebox.askyesno("VH Studio Art",self.t("registry_sync_confirm")):return
            cards=[dict(r["card"]) for r in self.lib.rows("cards") if r.get("card") and not r.get("package")]
            if not cards:raise ValueError(self.t("custom_select_card"))
            identifier=self.direct_gate()
            if identifier is None:return
            self.job(lambda:("registry_synced",audit_live_gate(root,cards,identifier or None)))
        except Exception as e:self.error(e)

    def set_registry_snapshot(self,report):
        candidate=RegistrySnapshot(report)
        self.registry_snapshot=candidate if candidate.valid_for(roots()) else None
        if self.registry_snapshot is None:raise ValueError(self.t("registry_stale"))
        self.render()

    def audit_live(self):
        if not self.ready():return
        try:
            root,store=connected(self)
            selected=self.tables["cards"].selection()
            chosen=messagebox.askyesnocancel("VH Studio Art",self.t("gate_scan_scope"))
            if chosen is None:return
            if chosen:
                rows=[r for r in self.lib.rows("cards") if not r.get("package")]
            else:
                rows=[self.views["cards"][int(i)] for i in selected] if self.categories[self.tabs.index("current")]=="cards" else []
                rows=[r for r in rows if not r.get("package")]
            if not rows:raise ValueError(self.t("custom_select_card"))
            identifier=self.direct_gate()
            if identifier is None:return
            filename=filedialog.asksaveasfilename(defaultextension=".json",initialfile="live-overframe-audit.json",filetypes=[("JSON","*.json")])
            if not filename:return
            dest=checked_destination(filename,[self.root,self.lib.root,*forbidden_roots(roots())])
            if dest.suffix.lower()!=".json":raise ValueError("JSON extension required.")
            cards=[dict(r["card"]) for r in rows]
            def work():
                report=audit_live_gate(root,cards,identifier or None)
                safe_output(dest,lambda stream:stream.write(json.dumps(report,ensure_ascii=False,indent=2).encode("utf-8")))
                return ("gate_audit",report,str(dest))
            self.job(work)
        except Exception as e:self.error(e)

    def audit_registry(self):
        if not self.ready():return
        try:
            rows=self.selected_overframes()
            locations=roots()
            if not locations:raise ValueError(self.t("resource_disconnected"))
            identifier=simpledialog.askstring("VH Studio Art",self.t("gate_id_prompt"),parent=self.parent.winfo_toplevel(),initialvalue="")
            if identifier is None:return
            identifier=identifier.strip().lower() or None
            chosen=filedialog.asksaveasfilename(defaultextension=".json",initialfile="registration-review.json",filetypes=[("JSON","*.json")])
            if not chosen:return
            dest=Path(chosen).resolve()
            from core.transactions.collection_export import forbidden_roots,checked_destination
            checked_destination(dest,[self.root,self.lib.root,*forbidden_roots(locations)])
            if dest.suffix.lower()!=".json":raise ValueError("JSON extension required.")
            def work():
                ref,pairs=load_registry(locations,identifier)
                report=plan_additions(pairs,[r["card"] for r in rows])
                report["bundle"]=ref
                safe_output(dest,lambda stream:stream.write(json.dumps(report,indent=2).encode("utf-8")))
                return len(rows)
            self.job(work)
        except Exception as e:self.error(e)
