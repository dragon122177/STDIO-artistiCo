"""Library view construction; actions and transactions remain in Workspace."""
import tkinter as tk
from tkinter import ttk
from core.resources.asset_reader import roots
from visual_library import Gallery
from ui.card_preview import CardPreview
from core.overframes.registry_sync import FILTERS
from core.catalog.library_order import MODES
from transaction_ui import apply_dialog,restore_dialog,overframe_dialog,restore_selected
import patch_recovery_ui

def menu_button(parent,label,items,side="left"):
    button=ttk.Menubutton(parent,text=label)
    menu=tk.Menu(button,tearoff=False)
    for item in items:
        if item is None:menu.add_separator()
        else:menu.add_command(label=item[0],command=item[1])
    button.configure(menu=menu)
    button.pack(side=side,padx=3)
    return button

def build_workspace(self):
    parent,t=self.parent,self.t
    bar=ttk.Frame(parent);bar.pack(fill="x",pady=(0,6))
    ttk.Label(bar,text=t("library_title"),font=("Segoe UI",17,"bold")).pack(side="left",padx=(0,12))
    menu_button(bar,t("menu_game"),[
        (t("detect_game"),self.detect_game),(t("connect_resources"),self.connect),
        (t("check_availability"),self.check_availability),(t("game_validation"),self.validate_game)])
    menu_button(bar,t("menu_catalog"),[
        (t("import_database"),self.import_database),(t("refresh_database"),self.refresh_database),
        (t("extract_cards"),self.extract_cards),(t("refresh_card_types"),self.refresh_card_types),
        (t("catalog_coverage"),self.export_catalog_coverage),(t("art_review"),self.review_alternate_art),
        ("CSV",self.import_catalog),None,(t("legacy_import"),self.import_legacy),
        (t("recover_registrations"),self.recover_registrations),(t("reload_library"),self.reload)])
    menu_button(bar,t("gate_control"),[
        (t("sync_registry"),self.sync_registry),(t("audit_live_gate"),self.audit_live),None,
        (t("gate_enable"),lambda:self.toggle_gate(True)),(t("gate_disable"),lambda:self.toggle_gate(False)),
        (t("gate_batch_enable"),lambda:self.batch_gate(True)),(t("gate_batch_disable"),lambda:self.batch_gate(False)),
        (t("restore_individual_of"),self.prepare_individual_restore)])
    menu_button(bar,t("menu_maintenance"),[
        (t("scan_mods"),self.scan_modifications),(t("restore_transaction"),lambda:restore_dialog(self)),
        (t("patch_recovery"),lambda:patch_recovery_ui.start(self))])
    self.root_status=tk.StringVar(value=t("resource_connected") if roots() else t("resource_disconnected"))
    connection=ttk.Frame(parent);connection.pack(fill="x",pady=(0,4))
    ttk.Label(connection,textvariable=self.root_status).pack(side="left")
    ttk.Button(connection,text=t("retry_catalog"),command=self.load_game_cards).pack(side="right",padx=3)
    ttk.Button(connection,text=t("detect_game"),command=self.detect_game).pack(side="right",padx=3)
    ttk.Button(connection,text=t("connect_resources"),command=self.connect).pack(side="right",padx=3)
    sync=ttk.Frame(parent);sync.pack(fill="x",pady=(3,5))
    self.availability_filter=tk.StringVar(value="all")
    ttk.Label(sync,text=t("availability_filter")).pack(side="left",padx=5)
    self.availability_choice=ttk.Combobox(sync,state="readonly",width=22,values=[t(k) for k in ("availability_all","resource_local","resource_fallback","resource_missing","resource_invalid")]);self.availability_choice.current(0);self.availability_choice.pack(side="left")
    self.availability_choice.bind("<<ComboboxSelected>>",lambda _:self.schedule_search())
    filters=ttk.Frame(parent);filters.pack(fill="x",pady=(0,5))
    self.favorite_only=tk.BooleanVar(value=False)
    ttk.Checkbutton(filters,text=t("favorites_only"),variable=self.favorite_only,command=self.schedule_search).pack(side="left")
    ttk.Label(filters,text=t("card_type_filter")).pack(side="left",padx=(8,2))
    self.type_choice=ttk.Combobox(filters,state="readonly",width=16,values=[t("all_card_types")]);self.type_choice.current(0);self.type_choice.pack(side="left")
    self.type_choice.bind("<<ComboboxSelected>>",lambda _:self.schedule_search())
    self.mod_keys=("mod_all","mod_verified","mod_partial","mod_conflict","mod_recovery","mod_imported","mod_no_change","mod_unknown","mod_restored_previous","mod_legacy")
    self.mod_choice=ttk.Combobox(filters,state="readonly",width=19,values=[t(k) for k in self.mod_keys]);self.mod_choice.current(0);self.mod_choice.pack(side="left",padx=5)
    self.mod_choice.bind("<<ComboboxSelected>>",lambda _:self.schedule_search())
    menu_button(filters,t("menu_favorites"),[(t("favorite_add"),lambda:self.favorite_selected(True)),(t("favorite_remove"),lambda:self.favorite_selected(False))])
    self.export_queue={}
    self.availability={}
    self.availability_roots=()
    self.queue_label=tk.StringVar()
    self.query=tk.StringVar()
    self.page=0;self.page_size=400;self.render_pending=None
    self.gallery_enabled=tk.BooleanVar(value=True)
    self.galleries={};self.list_areas={};self.card_previews={}
    self.page_text=tk.StringVar()
    search=ttk.Frame(parent);search.pack(fill="x",pady=(0,8))
    ttk.Label(search,text=t("library_search")).pack(side="left")
    ttk.Entry(search,textvariable=self.query).pack(side="left",fill="x",expand=True,padx=6)
    self.registry_choice=ttk.Combobox(search,state="readonly",width=24,values=[t(k) for k in FILTERS])
    self.registry_choice.current(0);self.registry_choice.pack(side="right")
    self.registry_choice.bind("<<ComboboxSelected>>",lambda _:self.schedule_search())
    self.reset_filters_button=ttk.Button(sync,text=t("reset_library_filters"),command=self.reset_filters)
    self.reset_filters_button.pack(side="right",padx=3)
    self.sort_choice=ttk.Combobox(sync,state="readonly",width=20,values=[t(k) for k in MODES])
    self.sort_choice.current(0);self.sort_choice.pack(side="right",padx=4)
    self.sort_choice.bind("<<ComboboxSelected>>",lambda _:self.schedule_search())
    ttk.Label(sync,text=t("library_sort")).pack(side="right",padx=3)
    nav=ttk.Frame(parent);nav.pack(fill="x",pady=(0,6))
    ttk.Button(nav,text=t("previous_page"),command=lambda:self.move_page(-1)).pack(side="left")
    ttk.Label(nav,textvariable=self.page_text).pack(side="left",padx=8)
    ttk.Button(nav,text=t("next_page"),command=lambda:self.move_page(1)).pack(side="left")
    ttk.Checkbutton(nav,text=t("visual_library"),variable=self.gallery_enabled,command=self.switch_view).pack(side="left",padx=6)
    ttk.Button(nav,textvariable=self.queue_label,command=self.show_export).pack(side="right")
    self.update_queue_label()
    menu_button(nav,t("menu_packages"),[(t("apply_zip"),lambda:apply_dialog(self)),(t("restore_transaction"),lambda:restore_dialog(self))],side="right")
    self.tabs=ttk.Notebook(parent);self.tabs.pack(fill="both",expand=True)
    self.tables={};self.views={};self.categories=("cards","overframes","sleeves","accessories","animations","standard")
    for category in self.categories:
        tab=ttk.Frame(self.tabs,padding=8);self.tabs.add(tab,text=t(category))
        actions=ttk.Frame(tab);actions.pack(fill="x",pady=(0,8))
        if category in ("cards","overframes"):
            ttk.Button(actions,text=t("open_overframe"),command=lambda c=category:self.open(c)).pack(side="left",padx=3)
        if category in ("cards","sleeves","accessories"):
            ttk.Button(actions,text=t("textures"),command=lambda c=category:self.preview(c)).pack(side="left",padx=3)
        if category=="cards":
            ttk.Button(actions,text=t("new_custom_of"),command=self.new_custom).pack(side="left",padx=3)
        if category=="overframes":
            ttk.Button(actions,text=t("reapply_saved"),command=self.reapply_saved).pack(side="left",padx=3)
        imports=[(t("import_overframes" if category in ("cards","overframes") else "import_zip"),lambda c=category:self.import_package("overframes" if c=="cards" else c))]
        if category=="cards":
            imports.extend([(t("import_database"),self.import_database),("CSV",self.import_catalog),(t("legacy_import"),self.import_legacy)])
        menu_button(actions,t("menu_import"),imports)
        exports=[(t("export_package"),lambda c=category:self.export(c,True))]
        if category in ("cards","overframes"):
            exports.append((t("export_overframe"),lambda c=category:self.export(c,False)))
        if category in ("cards","sleeves","accessories"):
            exports.append((t("add_selection"),lambda c=category:self.add_selection(c)))
        if category=="overframes":exports.append((t("merge_overframes"),self.merge_overframes))
        menu_button(actions,t("menu_export"),exports)
        advanced=[]
        if category in ("cards","overframes"):advanced.append((t("thumbnail_page"),lambda c=category:self.thumbnail_page(c)))
        if category=="cards":advanced.append((t("legacy_reopen"),self.reopen_legacy))
        if category=="animations":advanced.append((t("audit_animation"),self.audit_animation))
        if category=="overframes":
            advanced.extend([(t("audit_registry"),self.audit_registry),(t("apply_overframes"),lambda:overframe_dialog(self)),(t("patch_recovery"),lambda:patch_recovery_ui.start(self))])
        if category in ("cards","sleeves","accessories"):
            advanced.append((t("restore_selected"),lambda c=category:restore_selected(self,c)))
        if advanced:menu_button(actions,t("menu_advanced"),advanced)
        view_area=ttk.Frame(tab);view_area.pack(fill="both",expand=True)
        browse_area=view_area
        if category in ("cards","overframes"):
            split=ttk.Panedwindow(view_area,orient="horizontal");split.pack(fill="both",expand=True)
            browse_area=ttk.Frame(split);split.add(browse_area,weight=3)
            preview=CardPreview(split,self,category);split.add(preview.frame,weight=2)
            self.card_previews[category]=preview
        table_area=ttk.Frame(browse_area);table_area.pack(fill="both",expand=True)
        self.list_areas[category]=table_area
        tree=ttk.Treeview(table_area,columns=("favorite","name","id","bundle","detail","availability","mod","registry"),show="headings",selectmode="extended")
        for col,width in (("favorite",45),("name",250),("id",85),("bundle",100),("detail",140),("availability",125),("mod",145),("registry",150)):
            tree.heading(col,text=t({"favorite":"favorite_header","name":"asset_name","id":"id","bundle":"bundle_count","detail":"status","availability":"availability_header","mod":"mod_header","registry":"registry_header"}[col]))
            tree.column(col,width=width,minwidth=35 if col=="favorite" else 65)
        scroll=ttk.Scrollbar(table_area,orient="vertical",command=tree.yview);tree.configure(yscrollcommand=scroll.set)
        horizontal=ttk.Scrollbar(table_area,orient="horizontal",command=tree.xview);tree.configure(xscrollcommand=horizontal.set)
        horizontal.pack(side="bottom",fill="x")
        scroll.pack(side="right",fill="y");tree.pack(fill="both",expand=True)
        if category in ("cards","overframes"):tree.bind("<Double-1>",lambda _,c=category:self.open(c))
        self.tables[category]=tree
        if category in ("cards","overframes"):
            self.galleries[category]=Gallery(browse_area,tree,t,self.ready,lambda c=category:self.open(c))
            tree.bind("<<TreeviewSelect>>",lambda _,c=category:self.card_previews[c].selection_changed(),add="+")
        ttk.Label(tab,text=t("card_hint" if category in ("cards","overframes") else "zip_hint"),wraplength=950).pack(anchor="w",pady=(8,0))
    status_row=ttk.Frame(parent);status_row.pack(fill="x",pady=(8,0))
    ttk.Label(status_row,textvariable=self.status,wraplength=850).pack(side="left",fill="x",expand=True)
    self.catalog_bar=ttk.Progressbar(status_row,length=210,mode="determinate")
    self.catalog_bar.pack(side="right",padx=5)
    self.catalog_cancel_button=ttk.Button(status_row,text=t("cancel_scan"),command=self.cancel_catalog_scan,state="disabled")
    self.catalog_cancel_button.pack(side="right")
    self.query.trace_add("write",lambda *_:self.schedule_search())
    self.tabs.bind("<<NotebookTabChanged>>",lambda _:self.schedule_search())
    self.render()
    parent.after(100,self.poll)
