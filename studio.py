import os, queue, threading, tkinter as tk
from pathlib import Path
from tkinter import ttk, filedialog, messagebox, simpledialog
from catalog import refresh
import updater
from i18n import load_language, save_language, messages, available_languages
from core.imaging.frames_library import discover
from editor import Editor
from workspace import Workspace
from version import VERSION
from ui.studio_theme import configure_theme

ROOT=Path(__file__).resolve().parent

class Studio(tk.Tk):
    def __init__(self):
        super().__init__()
        self.title("VH Studio Art "+VERSION)
        self.lang=load_language()
        self.words=messages(self.lang)
        self.rows=[]
        self.filter=tk.StringVar()
        self.frame_image=None
        self.geometry("1320x820")
        self.minsize(1000,700)
        self.events=queue.Queue()
        self.busy=False
        self.path=tk.StringVar(value=os.environ.pop("VH_STUDIO_RESOURCE",""))
        self.update_events=queue.Queue()
        self.update_busy=False
        self.check_busy=False
        self.update_status=tk.StringVar(value=self.t("ready"))
        self.auto=tk.BooleanVar(value=updater.auto_enabled())
        self.status=tk.StringVar(value=self.t("select"))
        self.full=tk.BooleanVar(value=os.environ.pop("VH_STUDIO_FULL","0")=="1")
        icon=Path(__file__).with_name("studio.ico")
        if os.name=="nt" and icon.is_file():
            try: self.iconbitmap(str(icon))
            except tk.TclError: pass
        configure_theme(self)
        outer=ttk.Frame(self,padding=10);outer.pack(fill="both",expand=True)
        header=ttk.Frame(outer);header.pack(fill="x",pady=(0,6))
        ttk.Label(header,text="VH Studio Art",font=("Segoe UI",20,"bold")).pack(side="left")
        ttk.Label(header,text="v"+VERSION).pack(side="left",padx=8)
        self.check_button=ttk.Button(header,text=self.t("check_updates"),command=lambda:self.git_work(False))
        self.check_button.pack(side="right")
        ttk.Label(header,textvariable=self.update_status,wraplength=350).pack(side="right",padx=6)
        tabs=ttk.Notebook(outer);tabs.pack(fill="both",expand=True)
        library_tab=ttk.Frame(tabs,padding=8);tabs.add(library_tab,text=self.t("library_title"))
        editor_tab=ttk.Frame(tabs,padding=8);tabs.add(editor_tab,text=self.t("editor"))
        frame_tab=ttk.Frame(tabs,padding=8);tabs.add(frame_tab,text=self.t("frames"))
        catalog_tab=ttk.Frame(tabs,padding=8);tabs.add(catalog_tab,text=self.t("diagnostics"))
        settings_tab=ttk.Frame(tabs,padding=16);tabs.add(settings_tab,text=self.t("settings"))
        self.settings_tab=settings_tab
        self.build_settings(settings_tab)
        self.editor=Editor(editor_tab,self.t,ROOT,lambda:not self.update_busy and not self.busy and not (getattr(self,"workspace",None) and (self.workspace.busy or self.workspace.texture_open)))
        self.workspace=Workspace(library_tab,self.t,ROOT,lambda:not self.update_busy and not self.busy,
            lambda card,img,legacy=None,auto_frame=False:self.open_card(tabs,editor_tab,card,img,legacy,auto_frame))
        self.editor.apply_callback=self.workspace.apply_current
        self.editor.link_callback=self.workspace.load_link_arrows
        self.editor.identity_callback=self.workspace.resolve_editor_identity
        self.build_frames(frame_tab)
        row=ttk.Frame(catalog_tab);row.pack(fill="x")
        ttk.Entry(row,textvariable=self.path).pack(side="left",fill="x",expand=True)
        self.browse=ttk.Button(row,text=self.t("browse"),command=self.choose);self.browse.pack(side="left",padx=6)
        self.button=ttk.Button(row,text=self.t("refresh"),command=self.scan);self.button.pack(side="left")
        ttk.Button(row,text=self.t("game_validation"),command=self.workspace.validate_game).pack(side="left",padx=4)
        ttk.Checkbutton(catalog_tab,text=self.t("full"),variable=self.full).pack(anchor="w",pady=8)
        ttk.Label(catalog_tab,textvariable=self.status,wraplength=800).pack(anchor="w",pady=8)
        ttk.Label(catalog_tab,text=self.t("search")).pack(anchor="w")
        ttk.Entry(catalog_tab,textvariable=self.filter).pack(fill="x",pady=(0,6))
        self.filter.trace_add("write",lambda *_:self.render_rows())
        table_area=ttk.Frame(catalog_tab);table_area.pack(fill="both",expand=True)
        self.table=ttk.Treeview(table_area,columns=("id","status","size"),show="headings")
        for col in ("id","status","size"):self.table.heading(col,text=self.t(col))
        scroll=ttk.Scrollbar(table_area,orient="vertical",command=self.table.yview)
        self.table.configure(yscrollcommand=scroll.set)
        scroll.pack(side="right",fill="y");self.table.pack(fill="both",expand=True)
        ttk.Label(catalog_tab,text=self.t("readonly"),wraplength=800).pack(anchor="w",pady=8)
        self.protocol("WM_DELETE_WINDOW",self.close)
        self.after(100,self.poll)
        self.after(150,self.poll_update)
        if os.environ.pop("VH_STUDIO_SKIP_GAME","0")!="1":
            self.after(100,self.workspace.auto_connect_game)
        if os.environ.pop("VH_STUDIO_SKIP_CHECK","0")!="1":
            self.after(500,self.startup_update_check)
    def build_settings(self,parent):
        language=ttk.LabelFrame(parent,text=self.t("language"),padding=12)
        language.pack(fill="x",pady=(0,12))
        self.language_box=ttk.Combobox(language,values=available_languages(),state="readonly",width=12)
        self.language_box.set(self.lang);self.language_box.pack(anchor="w")
        self.language_box.bind("<<ComboboxSelected>>",self.change_language)
        updates=ttk.LabelFrame(parent,text=self.t("settings_updates"),padding=12)
        updates.pack(fill="x",pady=(0,12))
        ttk.Label(updates,text=self.t("settings_update_hint"),wraplength=750).pack(anchor="w",pady=(0,8))
        row=ttk.Frame(updates);row.pack(fill="x")
        self.update_button=ttk.Button(row,text=self.t("update"),command=lambda:self.git_work(True))
        self.update_button.pack(side="left")
        self.settings_check_button=ttk.Button(row,text=self.t("check_updates"),command=lambda:self.git_work(False))
        self.settings_check_button.pack(side="left",padx=6)
        self.update_source_button=ttk.Button(row,text=self.t("update_source"),command=self.configure_update_source)
        self.update_source_button.pack(side="left",padx=6)
        ttk.Checkbutton(updates,text=self.t("auto"),variable=self.auto,command=self.save_auto).pack(anchor="w",pady=8)
        ttk.Label(updates,textvariable=self.update_status,wraplength=750).pack(anchor="w")

    def startup_update_check(self):
        self.git_work(False)

    def apply_when_idle(self):
        if not self.auto.get() or not updater.auto_enabled():return
        if self.editor.active:
            self.update_status.set(self.t("finish_editor"));return
        if self.busy or self.workspace.busy or self.workspace.texture_open or self.check_busy or self.update_busy or getattr(self.workspace,"profile_selection_open",False):
            self.after(1000,self.apply_when_idle);return
        self.git_work(True)

    def open_card(self,tabs,tab,card,img,legacy=None,auto_frame=False):
        if self.editor.open_card(card,img,legacy,auto_frame):tabs.select(tab)
    def t(self,key,**kwargs):
        return self.words[key].format(**kwargs)
    def change_language(self,event=None):
        try:
            save_language(self.language_box.get())
            messagebox.showinfo("VH Studio Art",self.t("langrestart"))
        except OSError as e:
            messagebox.showerror("VH Studio Art",str(e))
    def build_frames(self,parent):
        self.frame_status=tk.StringVar()
        top=ttk.Frame(parent);top.pack(fill="x")
        ttk.Button(top,text=self.t("framefolder"),command=self.choose_frames).pack(side="left")
        ttk.Label(top,textvariable=self.frame_status).pack(side="left",padx=8)
        body=ttk.Frame(parent);body.pack(fill="both",expand=True,pady=8)
        left=ttk.Frame(body);left.pack(side="left",fill="y")
        self.frame_list=tk.Listbox(left,width=30,exportselection=False)
        scroll=ttk.Scrollbar(left,command=self.frame_list.yview)
        self.frame_list.configure(yscrollcommand=scroll.set)
        scroll.pack(side="right",fill="y");self.frame_list.pack(fill="y",expand=True)
        self.frame_list.bind("<<ListboxSelect>>",self.preview_frame)
        self.frame_preview=ttk.Label(body,anchor="center");self.frame_preview.pack(side="left",fill="both",expand=True)
        ttk.Label(parent,text=self.t("framehint")).pack(anchor="w")
        # Module default: frames alongside the source, or private/local resources.
        local=Path(os.environ.get("LOCALAPPDATA") or Path.home()/".local/share")/"VHStudioArt"/"frames"
        self.load_frames(ROOT/"frames" if (ROOT/"frames").is_dir() else local)
    def choose_frames(self):
        folder=filedialog.askdirectory()
        if folder:self.load_frames(Path(folder))
    def load_frames(self,folder):
        try:self.frame_paths=discover(folder)
        except OSError as e:
            self.frame_status.set(self.t("frameerror",error=str(e)));return
        self.editor.set_frames(self.frame_paths)
        self.frame_list.delete(0,"end")
        self.frame_preview.configure(image="",text="")
        self.frame_image=None
        for path in self.frame_paths:self.frame_list.insert("end",path.stem)
        self.frame_status.set(self.t("framecount",count=len(self.frame_paths)) if self.frame_paths else self.t("framenone"))
        if self.frame_paths:
            self.frame_list.selection_set(0)
            self.preview_frame()
    def preview_frame(self,event=None):
        selected=self.frame_list.curselection()
        if not selected:return
        try:
            self.frame_image=tk.PhotoImage(file=str(self.frame_paths[selected[0]])).subsample(3,3)
            self.frame_preview.configure(image=self.frame_image,text="")
        except (tk.TclError,OSError) as e:
            self.frame_image=None
            self.frame_preview.configure(image="",text=self.t("frameerror",error=str(e)))
    def render_rows(self):
        term=self.filter.get().strip().casefold()
        self.table.delete(*self.table.get_children())
        for row in self.rows:
            translated=(row[0],self.t(row[1]),row[2])
            if not term or term in " ".join(map(str,translated)).casefold():
                self.table.insert("","end",values=translated)
    def configure_update_source(self):
        if self.update_busy or self.check_busy or self.busy or self.workspace.busy or self.workspace.texture_open:return
        try:current=updater.load_source()
        except (OSError,ValueError):current=updater.REPOSITORY
        value=simpledialog.askstring(self.t("update_source"),self.t("update_source_prompt"),initialvalue=current,parent=self)
        if value is None:return
        try:
            source=updater.normalize_source(value)
            if not messagebox.askyesno(self.t("update_source"),self.t("update_source_confirm",source=updater.source_url(source)),parent=self):return
            updater.save_source(source)
            self.auto.set(False)
            self.update_status.set(self.t("update_source_saved",source=source))
        except (OSError,ValueError) as e:messagebox.showerror(self.t("update_source"),str(e),parent=self)

    def save_auto(self):
        try:updater.save_auto(self.auto.get())
        except OSError as e:
            self.auto.set(updater.auto_enabled())
            messagebox.showerror(self.t("update"),str(e))
    def git_work(self,apply):
        if self.check_busy or self.update_busy:return
        if apply and (self.busy or self.workspace.busy or self.workspace.texture_open or getattr(self.workspace,"profile_selection_open",False)):
            self.update_status.set(self.t("update_wait_idle"));return
        if apply and self.editor.active:
            self.update_status.set(self.t("finish_editor"));return
        self.update_busy=bool(apply)
        self.check_busy=not apply
        self.check_button.configure(state="disabled")
        self.settings_check_button.configure(state="disabled")
        self.update_button.configure(state="disabled")
        self.update_source_button.configure(state="disabled")
        if apply:
            self.button.configure(state="disabled")
            self.browse.configure(state="disabled")
        self.update_status.set(self.t("installing") if apply else self.t("checking"))
        def work():
            try:
                self.update_events.put(("applied" if apply else "checked",updater.update(ROOT) if apply else updater.check(ROOT)))
            except Exception as e:self.update_events.put(("error",str(e)))
        threading.Thread(target=work,daemon=True).start()
    def poll_update(self):
        try:kind,result=self.update_events.get_nowait()
        except queue.Empty:
            self.after(150,self.poll_update);return
        was_applying=self.update_busy
        self.update_busy=False;self.check_busy=False
        self.check_button.configure(state="normal")
        self.settings_check_button.configure(state="normal")
        self.update_button.configure(state="normal")
        self.update_source_button.configure(state="normal")
        if was_applying:
            self.button.configure(state="normal")
            self.browse.configure(state="normal")
        if kind=="error":self.update_status.set(self.t("unavailable",error=result))
        elif kind=="checked":
            local,remote=result
            if local==remote:self.update_status.set(self.t("current",sha=local[:8]))
            else:
                self.update_status.set(self.t("available",sha=remote[:8]))
                if self.auto.get() and updater.auto_enabled():self.after_idle(self.apply_when_idle)
        elif result is None:self.update_status.set(self.t("already"))
        else:
            try:
                updater.restart(ROOT,self.path.get(),self.full.get())
                self.destroy()
                return
            except OSError as e:self.update_status.set(self.t("restart",error=str(e)))
        self.after(150,self.poll_update)
    def choose(self):
        p=filedialog.askdirectory()
        if p:self.path.set(p)
    def scan(self):
        if self.busy or self.update_busy:return
        path=self.path.get().strip()
        if not path:return
        full=self.full.get()
        store=Path(os.environ.get("LOCALAPPDATA") or Path.home()/".local/share")/"VHStudioArt"/"catalog"
        self.busy=True;self.button.configure(state="disabled");self.browse.configure(state="disabled");self.status.set(self.t("scanning"))
        def work():
            try:self.events.put((True,refresh(path,store,full)))
            except Exception as e:self.events.put((False,str(e)))
        threading.Thread(target=work,daemon=True).start()
    def poll(self):
        try:ok,result=self.events.get_nowait()
        except queue.Empty:
            self.after(100,self.poll);return
        self.busy=False;self.button.configure(state="normal");self.browse.configure(state="normal")
        if not ok:self.status.set(result)
        else:
            files,report=result
            new,changed=set(report["new"]),set(report["changed"])
            self.rows=[(k,"New" if k in new else "Changed" if k in changed else "Baseline" if report["baseline"] else "Unchanged",v["size"]) for k,v in files.items()]
            self.rows.extend((k,"Missing","") for k in report["missing"])
            self.render_rows()
            self.status.set(self.t("summary",total=report["total"],new=len(new),changed=len(changed),missing=len(report["missing"])))
        self.after(100,self.poll)
    def close(self):
        if self.busy or self.update_busy or self.workspace.busy or self.workspace.texture_open:messagebox.showinfo("VH Studio Art",self.t("busy"))
        elif not self.editor.active or messagebox.askyesno("VH Studio Art",self.t("discard_editor")):self.destroy()
if __name__=="__main__":
    import sys
    if getattr(sys,"frozen",False):
        import release_updater
        if "--package-check" in sys.argv:
            raise SystemExit(release_updater.package_check(ROOT))
        if release_updater.forward_to_installed():raise SystemExit(0)
    Studio().mainloop()
