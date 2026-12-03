"""Layered editor UI, independent from legacy application source."""
import tkinter as tk
import queue,threading
from tkinter import ttk,filedialog,messagebox,colorchooser,simpledialog
from pathlib import Path
from dataclasses import asdict
from core.imaging.compositor import available,load_image,export_png,SIZE
from core.catalog.library import card_meta,write_overframe
from core.imaging.art_stage import Placement,compose,save_project,read_project
from core.resources.asset_reader import roots
from core.transactions.collection_export import forbidden_roots
from core.imaging.subject_mask import masked,load_mask
from mask_dialog import MaskDialog
from core.imaging.local_ai import upscale,near_512
from core.imaging.frame_preferences import FrameDefaults,default_path,card_kind
from frame_gallery import FrameGallery
from ui.editor_layout import build_editor
from core.imaging.render_cache import LayerCache
from core.imaging.link_markers import DIRECTIONS,validate_mask
from time import perf_counter

class Editor:
    def __init__(self,parent,t,root,allowed):
        self.parent,self.t,self.root,self.allowed=parent,t,root,allowed
        self.apply_callback=None;self.identity_callback=None
        self.link_callback=None;self.link_mask=0
        self.art=self.frame=self.background=self.lore_texture=self.frame_texture=None
        self.card=self.original=None
        self.subject_mask=None
        self.auto_upscale_model=None
        self.pending=self.photo=None
        self.render_cache=LayerCache()
        self.preview_image=None;self.preview_size=None;self.canvas_item=None
        self.frame_paths={}
        self.status=tk.StringVar(value=t("editor_hint"))
        if not available():
            ttk.Label(parent,text=t("editor_dependency"),wraplength=760).pack(anchor="w",pady=12);return
        from PIL import ImageTk
        self.ImageTk=ImageTk
        self.style=""
        self.defaults=None
        try:self.defaults=FrameDefaults(default_path())
        except Exception as e:self.status.set(t("editor_error",error=str(e)))
        self.lore_color=None
        self.frame_color=None;self.frame_strength=tk.DoubleVar(value=100)
        self.subject_vars=self.make_vars()
        self.bg_vars=self.make_vars()
        self.front=tk.BooleanVar(value=True);self.lore_top=tk.BooleanVar(value=True)
        self.fa=tk.DoubleVar(value=100);self.strength=tk.DoubleVar(value=100)
        self.card_label=tk.StringVar(value=t("no_card"));self.art_name=tk.StringVar(value=t("no_art"))
        self.bg_name=tk.StringVar(value=t("no_background"));self.finish_label=tk.StringVar(value=t("original_finish"))
        build_editor(self)

    def make_vars(self):
        return [tk.DoubleVar(value=100),tk.DoubleVar(value=0),tk.DoubleVar(value=0),tk.BooleanVar(value=True),tk.DoubleVar(value=100),tk.IntVar(value=0),tk.BooleanVar(value=False),tk.BooleanVar(value=False)]

    def slider(self,parent,label,var,lo,hi):
        row=ttk.Frame(parent);row.pack(fill="x",pady=(5,0))
        ttk.Label(row,text=label).pack(side="left")
        val=tk.StringVar(value=str(round(var.get())))
        def changed(*_):
            val.set(str(round(var.get())));self.schedule()
        var.trace_add("write",changed)
        ttk.Label(row,textvariable=val).pack(side="right")
        ttk.Scale(parent,from_=lo,to=hi,variable=var).pack(fill="x")

    def position_controls(self,parent,variables):
        row=ttk.Frame(parent);row.pack(fill="x",pady=8)
        for key,cmd in (("center_picture",lambda:self.center(variables)),("fit_picture",lambda:self.fit(variables,False)),("fill_picture",lambda:self.fit(variables,True))):
            ttk.Button(row,text=self.t(key),command=cmd).pack(side="left",expand=True,fill="x")
        for key,var,lo,hi in (("scale",variables[0],10,400),("offset_x",variables[1],-704,704),("offset_y",variables[2],-1024,1024),("art_alpha",variables[4],0,100)):
            self.slider(parent,self.t(key),var,lo,hi)
        orient=ttk.Frame(parent);orient.pack(fill="x",pady=5)
        ttk.Button(orient,text=self.t("rotate_left"),command=lambda:self.rotate(variables,-90)).pack(side="left",expand=True,fill="x")
        ttk.Button(orient,text=self.t("rotate_right"),command=lambda:self.rotate(variables,90)).pack(side="left",expand=True,fill="x")
        ttk.Checkbutton(parent,text=self.t("native_mirror"),variable=variables[6],command=self.schedule).pack(anchor="w")
        ttk.Checkbutton(parent,text=self.t("full_canvas_layer"),variable=variables[7],command=self.schedule).pack(anchor="w")
        ttk.Label(parent,text=self.t("layer_drag_hint"),wraplength=290).pack(anchor="w",pady=3)

    def rotate(self,v,amount):
        if self.allowed():v[5].set((v[5].get()+amount)%360);self.schedule()

    def center(self,v):
        v[1].set(0);v[2].set(0);self.schedule()

    def fit(self,v,fill):
        v[0].set(100);v[3].set(fill);self.center(v)

    def placement(self,v):
        return Placement(v[0].get()/100,round(v[1].get()),round(v[2].get()),v[3].get(),v[4].get()/100,v[5].get(),v[6].get(),v[7].get())

    def put_position(self,v,p):
        for var,value in zip(v,(p.scale*100,p.x,p.y,p.fill,p.alpha*100,p.rotation,p.mirror,p.full_canvas)):var.set(value)

    @property
    def active(self):
        return any(v is not None for v in (self.art,self.frame,self.background,self.lore_texture,self.frame_texture))

    def set_frames(self,paths):
        if not available():return
        self.frame_paths={p.stem:p for p in paths}
        self.frames.configure(values=(self.t("no_frame"),*sorted(self.frame_paths)))
        if not self.frame_choice.get():self.frame_choice.set(self.t("no_frame"))

    def pick(self,attr,label):
        if not self.allowed():return
        path=filedialog.askopenfilename(filetypes=[("Images","*.png *.jpg *.jpeg *.webp")])
        if not path:return
        try:
            image=load_image(path)
            setattr(self,attr,image);label.set(Path(path).name)
            if attr=="art":
                self.subject_mask=None;self.put_position(self.subject_vars,Placement(full_canvas=image.size==SIZE))
            if attr=="background":
                self.put_position(self.bg_vars,Placement(full_canvas=image.size==SIZE))
            self.schedule()
            if attr=="art" and self.auto_upscale_model and near_512(image):self.run_upscale(self.auto_upscale_model,2)
            return True
        except Exception as e:self.error(e);return False

    def quick_pick(self,attr,label,tab):
        if self.pick(attr,label):
            if attr=="art":self.front.set(True)
            self.controls.select(tab)
            self.schedule()

    def configure_auto_upscale(self):
        if not self.allowed():return
        if self.auto_upscale_model:
            self.auto_upscale_model=None;self.status.set(self.t("upscale_auto_off"));return
        if not messagebox.askyesno("VH Studio Art",self.t("upscale_auto_notice")):return
        path=filedialog.askopenfilename(filetypes=[("Real-ESRGAN x2 ONNX","*.onnx")])
        if path:self.auto_upscale_model=path;self.status.set(self.t("upscale_auto_on"))

    def upscale_subject(self):
        if not self.allowed() or self.art is None:return
        if not messagebox.askyesno("VH Studio Art",self.t("upscale_notice")):return
        path=filedialog.askopenfilename(filetypes=[("Real-ESRGAN ONNX","*.onnx")])
        if not path:return
        scale=simpledialog.askinteger("Real-ESRGAN",self.t("upscale_scale"),initialvalue=2,minvalue=2,maxvalue=4)
        if scale is None:return
        if scale not in (2,4):self.error(ValueError(self.t("upscale_scale")));return
        self.run_upscale(path,scale)

    def run_upscale(self,path,scale):
        if not self.allowed() or self.art is None:return
        source=self.art;old_mask=self.subject_mask
        win=tk.Toplevel(self.parent);win.title("Real-ESRGAN");win.transient(self.parent.winfo_toplevel());win.grab_set()
        pane=ttk.Frame(win,padding=14);pane.pack(fill="both",expand=True)
        status=tk.StringVar(value=self.t("mask_ai_work"));ttk.Label(pane,textvariable=status,wraplength=440).pack(fill="x")
        bar=ttk.Progressbar(pane,mode="determinate",maximum=100,length=380);bar.pack(fill="x",pady=8)
        events=queue.Queue();cancel=threading.Event()
        def stop():
            cancel.set();status.set(self.t("upscale_stopping"))
        win.protocol("WM_DELETE_WINDOW",stop)
        ttk.Button(pane,text=self.t("mask_cancel"),command=stop).pack(anchor="e")
        def work():
            try:events.put(("done",upscale(source,path,scale,progress=lambda n,total:events.put(("progress",100*n/total)),cancel=cancel.is_set)))
            except Exception as e:events.put(("error",str(e)))
        def poll():
            try:
                while True:
                    kind,value=events.get_nowait()
                    if kind=="progress":bar["value"]=value;continue
                    win.destroy()
                    if cancel.is_set():return
                    if kind=="error":self.error(ValueError(value));return
                    if self.art is not source or self.subject_mask is not old_mask or not self.allowed():return
                    if not self.review_upscale(source,value):return
                    from PIL import Image
                    self.art=value
                    if old_mask is not None:self.subject_mask=old_mask.resize(value.size,Image.Resampling.LANCZOS)
                    self.schedule();self.status.set(self.t("upscale_done",width=value.width,height=value.height))
                    return
            except queue.Empty:win.after(100,poll)
        threading.Thread(target=work,daemon=True).start();win.after(100,poll)

    def review_upscale(self,source,result):
        """Compare the same center region at a common display size before applying."""
        from PIL import Image,ImageTk
        win=tk.Toplevel(self.parent);win.title("Real-ESRGAN")
        win.transient(self.parent.winfo_toplevel());win.grab_set()
        pane=ttk.Frame(win,padding=12);pane.pack(fill="both",expand=True)
        ttk.Label(pane,text=self.t("upscale_confirm",width=result.width,height=result.height),wraplength=640).pack(fill="x",pady=(0,8))
        previews=ttk.Frame(pane);previews.pack(fill="both",expand=True)
        photos=[]
        for index,(image,key) in enumerate(((source,"upscale_before"),(result,"upscale_after"))):
            column=ttk.Frame(previews);column.grid(row=0,column=index,padx=5,sticky="n")
            ttk.Label(column,text=self.t(key)+f" · {image.width} × {image.height}").pack()
            w,h=image.size;cw,ch=max(1,w//2),max(1,h//2)
            x,y=(w-cw)//2,(h-ch)//2
            crop=image.crop((x,y,x+cw,y+ch))
            factor=min(300/crop.width,300/crop.height)
            crop=crop.resize((max(1,round(crop.width*factor)),max(1,round(crop.height*factor))),Image.Resampling.NEAREST)
            bg=Image.new("RGBA",crop.size,"#dddddd")
            photo=ImageTk.PhotoImage(Image.alpha_composite(bg,crop.convert("RGBA")));photos.append(photo)
            ttk.Label(column,image=photo).pack()
        ttk.Label(pane,text=self.t("upscale_preview_hint"),wraplength=640).pack(fill="x",pady=8)
        accepted=False
        def accept():
            nonlocal accepted
            accepted=True;win.destroy()
        bar=ttk.Frame(pane);bar.pack(fill="x")
        ttk.Button(bar,text=self.t("mask_cancel"),command=win.destroy).pack(side="right")
        ttk.Button(bar,text=self.t("mask_apply"),command=accept).pack(side="right",padx=5)
        win.protocol("WM_DELETE_WINDOW",win.destroy)
        win.wait_window()
        return accepted

    def clear_pick_up(self):
        if not self.allowed():return
        self.art=None;self.subject_mask=None;self.art_name.set(self.t("no_art"))
        self.put_position(self.subject_vars,Placement());self.schedule()

    def align_prepared(self):
        if not self.allowed():return
        matched=False
        for image,variables in ((self.art,self.subject_vars),(self.background,self.bg_vars)):
            if image is not None and image.size==SIZE:
                self.put_position(variables,Placement(full_canvas=True));matched=True
        if not matched:
            messagebox.showinfo("VH Studio Art",self.t("exact_canvas_hint"));return
        self.front.set(True);self.schedule()

    def mask(self):
        if self.art is None or not self.allowed():return
        path=filedialog.askopenfilename(filetypes=[("PNG","*.png")])
        if not path:return
        try:
            self.subject_mask=load_mask(path,self.art.size);self.schedule()
        except Exception as e:self.error(e)

    def edit_mask(self):
        if self.art is not None and self.allowed():MaskDialog(self)
    def reset_mask(self):
        if self.allowed():self.subject_mask=None;self.schedule()

    def use_original(self):
        if self.original is not None and self.allowed():
            self.background=self.original.copy();self.bg_name.set(self.t("loaded_texture"));self.put_position(self.bg_vars,Placement(full_canvas=self.original.size==SIZE));self.schedule()
    def remove_background(self):
        if not self.allowed():return
        self.background=None;self.bg_name.set(self.t("no_background"));self.schedule()
    def color(self,region="lore"):
        if self.frame is None or not self.allowed():return
        attr="frame_color" if region=="frame" else "lore_color"
        _,color=colorchooser.askcolor(color=getattr(self,attr) or "#dfcbb2",parent=self.parent.winfo_toplevel())
        if color:setattr(self,attr,color);self.finish_label.set(color);self.schedule()
    def reset_finish(self):
        if not self.allowed():return
        self.lore_color=self.frame_color=self.lore_texture=self.frame_texture=None
        self.frame_strength.set(100);self.strength.set(100);self.finish_label.set(self.t("original_finish"));self.schedule()
    def set_link_mask(self,mask):
        self.link_mask=validate_mask(mask)
        self.link_status.set(" ".join(d for i,d in enumerate(DIRECTIONS) if mask&(1<<i)))
        self.schedule()

    def edit_link_markers(self):
        if not self.allowed():return
        if self.style not in ("Link","OfGradientLink"):
            messagebox.showinfo("VH Studio Art",self.t("link_frame_required"));return
        win=tk.Toplevel(self.parent);win.title(self.t("link_arrows"))
        win.transient(self.parent.winfo_toplevel());win.grab_set()
        pane=ttk.Frame(win,padding=12);pane.pack(fill="both",expand=True)
        ttk.Label(pane,text=self.t("link_hint"),wraplength=300).grid(row=0,column=0,columnspan=3,pady=5)
        values=[tk.BooleanVar(value=bool(self.link_mask&(1<<i))) for i in range(8)]
        for i,(r,c) in enumerate(((1,0),(1,1),(1,2),(2,0),(2,2),(3,0),(3,1),(3,2))):
            ttk.Checkbutton(pane,text=DIRECTIONS[i],variable=values[i],style="Toolbutton").grid(row=r,column=c,padx=4,pady=4,sticky="nsew")
        def apply():
            self.set_link_mask(sum((1<<i) for i,v in enumerate(values) if v.get()));win.destroy()
        def load():
            win.destroy()
            if self.card and self.link_callback:self.link_callback(self.card["cardId"],self.set_link_mask)
            else:messagebox.showinfo("VH Studio Art",self.t("choose_card_first"))
        ttk.Button(pane,text=self.t("link_read_game"),command=load).grid(row=4,column=0,columnspan=3,sticky="ew",pady=5)
        ttk.Button(pane,text=self.t("frame_use_selected"),command=apply).grid(row=5,column=0,columnspan=3,sticky="ew")
    def set_frame(self,key):
        if not self.allowed():return False
        try:
            if key and key not in self.frame_paths:raise ValueError(self.t("frame_default_missing"))
            frame=load_image(self.frame_paths[key],True) if key else None
            self.frame=frame;self.style=key
            self.frame_choice.set(key or self.t("no_frame"))
            self.frame_caption.set(key or self.t("no_frame"))
            self.schedule();return True
        except Exception as e:self.error(e);return False
    def select_frame(self,event=None):
        key=self.frame_choice.get()
        if key==self.t("no_frame"):key=""
        if not self.set_frame(key):self.frame_choice.set(self.style or self.t("no_frame"))
    def show_gallery(self):
        if self.allowed():FrameGallery(self)
    def use_default(self,quiet=False):
        if not self.allowed():return
        key=self.defaults.choose(self.card,self.frame_paths) if self.defaults is not None else None
        if key is None:
            if not quiet:messagebox.showinfo("VH Studio Art",self.t("frame_default_missing"))
            return
        self.set_frame(key)
    def remember_default(self):
        if not self.allowed():return
        if self.defaults is None or not card_kind(self.card):
            messagebox.showinfo("VH Studio Art",self.t("frame_default_missing"));return
        if self.style and self.style not in self.frame_paths:
            messagebox.showinfo("VH Studio Art",self.t("frame_default_missing"));return
        if not messagebox.askyesno("VH Studio Art",self.t("frame_default_confirm",kind=card_kind(self.card),style=self.style or self.t("no_frame"))):return
        try:self.defaults.remember(self.card,self.style);self.status.set(self.t("frame_default_saved"))
        except Exception as e:self.error(e)
    def reset_default(self):
        if self.defaults is None or not self.allowed():return
        try:self.defaults.reset(self.card);self.use_default()
        except Exception as e:self.error(e)

    def reset(self):
        self.fit(self.subject_vars,True);self.fit(self.bg_vars,True)
        for v in (self.subject_vars,self.bg_vars):v[4].set(100);v[5].set(0);v[6].set(False);v[7].set(False)
        self.front.set(True);self.lore_top.set(True);self.fa.set(100);self.reset_finish()

    def clear(self,ask=True):
        if not self.allowed():return False
        if ask and self.active and not messagebox.askyesno("VH Studio Art",self.t("discard_editor")):return False
        self.art=self.background=self.frame=self.original=self.card=None
        self.subject_mask=None
        self.render_cache.clear();self.preview_image=None;self.preview_size=None
        self.style="";self.frame_choice.set(self.t("no_frame"));self.frame_caption.set(self.t("no_frame"));self.set_link_mask(0)
        self.card_label.set(self.t("no_card"));self.art_name.set(self.t("no_art"));self.bg_name.set(self.t("no_background"))
        self.reset();return True

    def open_card(self,card,image,legacy=None,auto_frame=False):
        if not available() or not self.allowed():return False
        if self.active and not messagebox.askyesno("VH Studio Art",self.t("discard_editor")):return False
        # Prepare legacy layer geometry before discarding the current composition.
        try:
            frame=load_image(self.frame_paths[legacy["style"]],True) if legacy else None
            if legacy:compose(masked(legacy["subject"],legacy.get("mask")),legacy["background"],frame,legacy["style"],legacy["subject_pos"],legacy["background_pos"])
        except Exception as e:
            if image is None:self.error(e);return False
            if not messagebox.askyesno("VH Studio Art",self.t("legacy_fallback",error=str(e))):return False
            legacy=None;frame=None
        self.clear(False)
        self.card=dict(card)
        self.original=image
        self.art=image
        self.card_label.set(card["name"]+" · "+str(card["cardId"]))
        self.art_name.set(self.t("loaded_texture") if image is not None else self.t("no_art"))
        if legacy:
            self.art=legacy["subject"];self.subject_mask=legacy.get("mask");self.background=legacy["background"];self.frame=frame;self.style=legacy["style"]
            self.frame_choice.set(self.style);self.frame_caption.set(self.style);self.put_position(self.subject_vars,legacy["subject_pos"]);self.put_position(self.bg_vars,legacy["background_pos"])
            self.bg_name.set(self.t("background_tab") if self.background is not None else self.t("no_background"))
        elif auto_frame and (image is None or image.size!=SIZE):
            self.use_default(quiet=True)
        self.schedule();return True

    def render_args(self):
        return (self.art,self.subject_mask,self.background,self.frame,self.style,self.placement(self.subject_vars),self.placement(self.bg_vars),
            self.front.get(),self.lore_top.get(),self.lore_color,self.lore_texture,self.frame_texture,self.strength.get()/100,self.fa.get()/100,self.frame_color,self.frame_strength.get()/100,self.link_mask)
    def result(self):
        # Export always recomputes from full-resolution source layers.
        subject,mask,*rest=self.render_args()
        return compose(masked(subject,mask),*rest)

    def active_layer(self):
        tab=self.controls.index("current")
        if tab==0 and self.art is not None:return self.subject_vars
        if tab==1 and self.background is not None:return self.bg_vars
        return None
    def press(self,event):
        v=self.active_layer()
        if v is not None and self.allowed():
            self.drag_origin=(v,event.x,event.y,v[1].get(),v[2].get())
    def drag(self,event):
        if self.drag_origin is None or not self.allowed():return
        v,x,y,ox,oy=self.drag_origin
        v[1].set(max(-704,min(704,ox+(event.x-x)/self.preview_scale)))
        v[2].set(max(-1024,min(1024,oy+(event.y-y)/self.preview_scale)))
    def zoom_layer(self,event):
        v=self.active_layer()
        if v is None or not self.allowed():return
        up=getattr(event,"num",None)==4 or getattr(event,"delta",0)>0
        v[0].set(max(10,min(400,v[0].get()*(1.05 if up else 1/1.05))))
        return "break"
    def schedule(self):
        # Coalesce rapid events, but do not restart the timer on every drag.
        if self.pending is None:self.pending=self.parent.after(25,self.render)
    def render(self):
        self.pending=None
        start=perf_counter()
        try:
            image=self.render_cache.render(*self.render_args())
            factor=max(.05,min((self.canvas.winfo_width()-16)/SIZE[0],(self.canvas.winfo_height()-16)/SIZE[1],1))
            self.preview_scale=factor
            size=tuple(max(1,round(n*factor)) for n in SIZE)
            if image is not self.preview_image or size!=self.preview_size or self.photo is None:
                self.photo=self.ImageTk.PhotoImage(self.render_cache.preview(image,size))
                self.preview_image=image;self.preview_size=size
                if self.canvas_item is None:
                    self.canvas_item=self.canvas.create_image(0,0,image=self.photo)
                else:self.canvas.itemconfigure(self.canvas_item,image=self.photo)
            self.canvas.coords(self.canvas_item,self.canvas.winfo_width()//2,self.canvas.winfo_height()//2)
            self.render_status.set(self.t("preview_timing",ms=round((perf_counter()-start)*1000)))
        except Exception as e:self.status.set(self.t("editor_error",error=str(e)))
    def error(self,e):messagebox.showerror("VH Studio Art",self.t("editor_error",error=str(e)))
    def destination(self,suffix,name):
        p=filedialog.asksaveasfilename(defaultextension=suffix,initialfile=name,filetypes=[(suffix,"*"+suffix)])
        if not p:return None
        dest=Path(p).resolve()
        if dest.suffix.lower()!=suffix or any(q==dest or q in dest.parents for q in [self.root,*forbidden_roots(roots())]):
            raise ValueError(self.t("outside_repo"))
        return dest
    def save_project(self):
        if not self.active or not self.allowed():return
        try:
            p=self.destination(".vhproject","VH-Art.vhproject")
            if not p:return
            settings={"card":self.card,"style":self.style,"subject":asdict(self.placement(self.subject_vars)),"background":asdict(self.placement(self.bg_vars)),
                "front":self.front.get(),"lore_top":self.lore_top.get(),"lore_color":self.lore_color,"strength":self.strength.get()/100,"frame_alpha":self.fa.get()/100,"frame_color":self.frame_color,"frame_strength":self.frame_strength.get()/100,"link_mask":self.link_mask}
            save_project(p,settings,{"subject":self.art,"subject_mask":self.subject_mask,"background":self.background,"frame":self.frame,"lore_texture":self.lore_texture,"frame_texture":self.frame_texture,"original":self.original})
            self.status.set(self.t("export_done",path=str(p)))
        except Exception as e:self.error(e)
    def open_project(self):
        if not self.allowed():return
        p=filedialog.askopenfilename(filetypes=[("VH project","*.vhproject")])
        if not p:return
        try:
            s,l=read_project(p)
            a,b=Placement(**s["subject"]),Placement(**s["background"])
            style=s["style"]
            if not isinstance(style,str) or len(style)>100:raise ValueError("Invalid frame style.")
            card=s.get("card")
            if card:
                if card.get("artId") and card.get("overframeBaseId"):card={**card_meta(card),"cardType":card.get("cardType","")}
                elif not isinstance(card.get("name"),str) or type(card.get("cardId")) is not int:raise ValueError("Invalid card metadata.")
            compose(masked(l.get("subject"),l.get("subject_mask")),l.get("background"),l.get("frame"),style,a,b,s["front"],s["lore_top"],s["lore_color"],l.get("lore_texture"),l.get("frame_texture"),s["strength"],s["frame_alpha"],s.get("frame_color"),s.get("frame_strength",1),s.get("link_mask",0))
            if not self.clear():return
            self.art=l.get("subject");self.subject_mask=l.get("subject_mask");self.background=l.get("background");self.frame=l.get("frame");self.lore_texture=l.get("lore_texture");self.frame_texture=l.get("frame_texture")
            self.style=style;self.card=card;self.original=l.get("original");self.set_link_mask(s.get("link_mask",0))
            self.frame_choice.set(style or self.t("no_frame"));self.frame_caption.set(style or self.t("no_frame"))
            self.put_position(self.subject_vars,a);self.put_position(self.bg_vars,b)
            self.front.set(s["front"]);self.lore_top.set(s["lore_top"]);self.lore_color=s["lore_color"]
            self.strength.set(s["strength"]*100);self.fa.set(s["frame_alpha"]*100)
            self.frame_color=s.get("frame_color");self.frame_strength.set(s.get("frame_strength",1)*100)
            self.card_label.set(card["name"] if card else self.t("no_card"))
            self.art_name.set(Path(p).name);self.bg_name.set(self.t("background_tab") if self.background is not None else self.t("no_background"))
            self.finish_label.set(self.lore_color or self.t("finish_tab"));self.schedule()
        except Exception as e:self.error(e)
    def export(self):
        if not self.active or not self.allowed():return
        try:
            p=self.destination(".png","VH-Art.png")
            if p:export_png(self.result(),p);self.status.set(self.t("export_done",path=str(p)))
        except Exception as e:self.error(e)
    def resolve_prepared_identity(self):
        if not self.allowed() or self.identity_callback is None:return
        if not self.card:
            messagebox.showinfo("VH Studio Art",self.t("choose_card_first"));return
        original=self.card
        def update(meta):
            if self.card is not original:return
            self.card={**original,**meta}
            self.status.set(self.t("identity_resolved_in_editor",art=meta["artId"],base=meta["overframeBaseId"]))
        self.identity_callback(dict(original),update)

    def apply_current(self):
        if not self.allowed() or not self.active or self.apply_callback is None:return
        if self.art is None and self.background is None:
            messagebox.showinfo("VH Studio Art",self.t("apply_needs_art"));return
        if not self.card:
            messagebox.showinfo("VH Studio Art",self.t("choose_card_first"));return
        if not self.card.get("artId") or not self.card.get("overframeBaseId"):
            if self.identity_callback is None:
                messagebox.showinfo("VH Studio Art",self.t("identity_pending_export"));return
            original=self.card
            def resolved(meta):
                if self.card is not original:return
                self.card={**original,**meta}
                if self.card.get("artId") and self.card.get("overframeBaseId"):
                    self.parent.after_idle(self.apply_current)
            self.identity_callback(dict(original),resolved);return
        try:
            card=card_meta(self.card)
            image=self.result()
            if image.getchannel("A").getbbox() is None:raise ValueError(self.t("apply_needs_art"))
            self.apply_callback(card,image,self.status)
        except Exception as e:self.error(e)

    def export_package(self):
        if not self.active or not self.allowed():return
        if not self.card:
            messagebox.showinfo("VH Studio Art",self.t("choose_card_first"));return
        if not self.card.get("artId") or not self.card.get("overframeBaseId"):
            messagebox.showinfo("VH Studio Art",self.t("identity_pending_export"));return
        try:
            p=self.destination(".overframes",str(self.card["cardId"])+".overframes")
            if p:write_overframe(p,self.card,self.result());self.status.set(self.t("export_done",path=str(p)))
        except Exception as e:self.error(e)
