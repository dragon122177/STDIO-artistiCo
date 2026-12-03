"""Modal full-resolution mask editor with a scaled preview."""
import queue,threading,tkinter as tk
from tkinter import ttk,filedialog,colorchooser,messagebox,simpledialog
from core.imaging.subject_mask import masked,color_mask,refine,stroke,predict_u2net
from core.imaging.local_ai import segment_point,merge_mask,SAM_CONFIGS
from core.imaging.text_cutout import text_cutout,refine_boundary,prompts

class MaskDialog:
    def __init__(self,editor):
        from PIL import Image,ImageTk
        self.editor,self.t=editor,editor.t
        self.source=editor.art
        self.mask=editor.subject_mask.copy() if editor.subject_mask is not None else Image.new("L",self.source.size,255)
        self.history=[];self.redo=[];self.pending=None;self.previous=None;self.busy=False
        self.events=queue.Queue();self.photo=None;self.rect=(0,0,1,1)
        self.sam_prompt=None
        self.win=tk.Toplevel(editor.parent)
        self.win.title(self.t("mask_editor"));self.win.geometry("960x680");self.win.minsize(660,500)
        self.win.transient(editor.parent.winfo_toplevel());self.win.grab_set()
        self.win.protocol("WM_DELETE_WINDOW",self.cancel)
        self.mode=tk.StringVar(value="erase")
        self.radius=tk.IntVar(value=24);self.amount=tk.IntVar(value=3)
        self.threshold=tk.IntVar(value=30);self.softness=tk.IntVar(value=12)
        self.key=(255,255,255)
        self.key_text=tk.StringVar(value="#ffffff")
        self.display=tk.StringVar(value="cutout")
        self.status=tk.StringVar(value=self.t("mask_hint"))
        outer=ttk.Frame(self.win,padding=10);outer.pack(fill="both",expand=True)
        controls=ttk.Frame(outer,width=230);controls.pack(side="left",fill="y",padx=(0,10))
        view=ttk.Frame(outer);view.pack(side="left",fill="both",expand=True)
        self.canvas=tk.Canvas(view,bg="#343941",highlightthickness=0)
        self.canvas.pack(fill="both",expand=True)
        self.canvas.bind("<Configure>",lambda _:self.schedule())
        self.canvas.bind("<ButtonPress-1>",self.press);self.canvas.bind("<B1-Motion>",self.move)
        self.canvas.bind("<ButtonRelease-1>",lambda _:setattr(self,"previous",None))
        for key,value in (("mask_erase","erase"),("mask_keep","keep")):
            ttk.Radiobutton(controls,text=self.t(key),variable=self.mode,value=value).pack(anchor="w")
        self.slider(controls,"mask_radius",self.radius,1,256)
        for key,value in (("mask_cutout","cutout"),("mask_grayscale","gray"),("mask_original","original")):
            ttk.Radiobutton(controls,text=self.t(key),variable=self.display,value=value,command=self.schedule).pack(anchor="w")
        ttk.Separator(controls).pack(fill="x",pady=6)
        row=ttk.Frame(controls);row.pack(fill="x")
        ttk.Button(row,text=self.t("mask_undo"),command=self.undo).pack(side="left")
        ttk.Button(row,text=self.t("mask_redo"),command=self.redo_one).pack(side="left",padx=4)
        self.slider(controls,"mask_refine_radius",self.amount,0,12)
        for key,mode in (("mask_feather","feather"),("mask_shrink","shrink"),("mask_grow","grow"),("mask_invert","invert")):
            ttk.Button(controls,text=self.t(key),command=lambda m=mode:self.adjust(m)).pack(fill="x",pady=2)
        tools=ttk.Frame(view);tools.pack(fill="x")
        ttk.Button(tools,text=self.t("mask_key"),command=self.pick_color).pack(side="left")
        ttk.Label(tools,textvariable=self.key_text).pack(side="left",padx=3)
        ttk.Button(tools,text=self.t("mask_chroma"),command=self.chroma).pack(side="left",padx=4)
        ttk.Button(tools,text=self.t("mask_ai"),command=self.ai).pack(side="left",padx=4)
        ttk.Button(tools,text=self.t("sam_point"),command=self.sam_pick).pack(side="left",padx=4)
        more=ttk.Frame(view);more.pack(fill="x")
        ttk.Button(more,text=self.t("sam3_text"),command=self.sam3).pack(side="left",padx=4)
        ttk.Button(more,text=self.t("matte_edges"),command=self.matte).pack(side="left",padx=4)
        self.slider(view,"mask_tolerance",self.threshold,0,255)
        self.slider(view,"mask_softness",self.softness,0,100)
        ttk.Label(view,textvariable=self.status,wraplength=640).pack(anchor="w",pady=5)
        bar=ttk.Frame(view);bar.pack(fill="x")
        ttk.Button(bar,text=self.t("mask_apply"),command=self.apply).pack(side="right")
        ttk.Button(bar,text=self.t("mask_cancel"),command=self.cancel).pack(side="right",padx=5)
        self.win.after(100,self.poll);self.schedule()
    def slider(self,parent,key,var,lo,hi):
        row=ttk.Frame(parent);row.pack(fill="x",pady=2)
        ttk.Label(row,text=self.t(key)).pack(side="left")
        ttk.Label(row,textvariable=var).pack(side="right")
        tk.Scale(parent,from_=lo,to=hi,orient="horizontal",variable=var,showvalue=False,highlightthickness=0).pack(fill="x")
    def checkpoint(self):
        self.history.append(self.mask.copy())
        # Bound history to approximately 96 MiB, at least two snapshots.
        max_count=max(2,min(20,(96*1024**2)//(self.mask.width*self.mask.height)))
        self.history=self.history[-max_count:];self.redo.clear()
    def undo(self):
        if self.busy or not self.history:return
        self.redo.append(self.mask);self.mask=self.history.pop();self.schedule()
    def redo_one(self):
        if self.busy or not self.redo:return
        self.history.append(self.mask);self.mask=self.redo.pop();self.schedule()
    def adjust(self,mode):
        if self.busy:return
        self.checkpoint();self.mask=refine(self.mask,mode,self.amount.get());self.schedule()
    def pick_color(self):
        if self.busy:return
        rgb,code=colorchooser.askcolor(color=self.key_text.get(),parent=self.win)
        if code:self.key=tuple(round(v) for v in rgb);self.key_text.set(code)
    def chroma(self):
        if self.busy:return
        self.checkpoint();self.mask=color_mask(self.source,self.key,self.threshold.get(),self.softness.get());self.schedule()
    def ai(self):
        if self.busy:return
        if not messagebox.askyesno("VH Studio Art",self.t("mask_ai_notice"),parent=self.win):return
        path=filedialog.askopenfilename(parent=self.win,filetypes=[("U2-Net ONNX","*.onnx")])
        if not path:return
        self.busy=True;self.status.set(self.t("mask_ai_work"))
        def work():
            try:self.events.put((True,predict_u2net(self.source,path)))
            except Exception as e:self.events.put((False,str(e)))
        threading.Thread(target=work,daemon=True).start()
    def sam_pick(self):
        if self.busy:return
        self.sam_prompt=None
        if not messagebox.askyesno("VH Studio Art",self.t("sam_notice"),parent=self.win):return
        path=filedialog.askopenfilename(parent=self.win,filetypes=[("SAM 2.1 checkpoint","*.pt")])
        if not path:return
        variant=simpledialog.askstring("SAM 2.1",self.t("sam_variant"),initialvalue="tiny",parent=self.win)
        if variant is None:return
        if variant not in SAM_CONFIGS:self.status.set(self.t("sam_variant"));return
        mode=simpledialog.askstring("SAM 2.1",self.t("sam_mode"),initialvalue="replace",parent=self.win)
        if mode is None:return
        if mode not in ("replace","add","subtract"):self.status.set(self.t("sam_mode"));return
        self.sam_prompt=(path,variant,mode);self.display.set("original");self.schedule()
        self.status.set(self.t("sam_click"))

    def sam_run(self,p):
        path,variant,mode=self.sam_prompt;self.sam_prompt=None
        old=self.mask.copy();self.busy=True;self.status.set(self.t("mask_ai_work"))
        def work():
            try:self.events.put((True,merge_mask(old,segment_point(self.source,p,path,variant),mode)))
            except Exception as e:self.events.put((False,str(e)))
        threading.Thread(target=work,daemon=True).start()

    def sam3(self):
        if self.busy:return
        self.sam_prompt=None
        if not messagebox.askyesno("SAM 3",self.t("sam3_notice"),parent=self.win):return
        folder=filedialog.askdirectory(parent=self.win,title="SAM 3")
        if not folder:return
        concepts=simpledialog.askstring("SAM 3",self.t("sam3_concepts"),initialvalue="character, creature",parent=self.win)
        if concepts is None:return
        items=simpledialog.askstring("SAM 3",self.t("sam3_accessories"),initialvalue="sword, wings, cape",parent=self.win)
        if items is None:return
        try:
            prompts(concepts)
            if items.strip():prompts(items)
        except ValueError as e:self.status.set(str(e));return
        self.busy=True;self.status.set(self.t("mask_ai_work"))
        def work():
            try:self.events.put((True,text_cutout(self.source,folder,concepts,items)))
            except Exception as e:self.events.put((False,str(e)))
        threading.Thread(target=work,daemon=True).start()

    def matte(self):
        if self.busy:return
        self.sam_prompt=None
        if not messagebox.askyesno("ViTMatte",self.t("sam3_notice"),parent=self.win):return
        folder=filedialog.askdirectory(parent=self.win,title="ViTMatte")
        if not folder:return
        band=simpledialog.askinteger("ViTMatte",self.t("matte_band"),initialvalue=8,minvalue=1,maxvalue=24,parent=self.win)
        if band is None:return
        previous=self.mask.copy()
        self.busy=True;self.status.set(self.t("mask_ai_work"))
        def work():
            try:self.events.put((True,refine_boundary(self.source,previous,folder,band)))
            except Exception as e:self.events.put((False,str(e)))
        threading.Thread(target=work,daemon=True).start()

    def poll(self):
        try:ok,value=self.events.get_nowait()
        except queue.Empty:self.win.after(100,self.poll);return
        self.busy=False
        if ok:self.checkpoint();self.mask=value;self.display.set("cutout");self.schedule();self.status.set(self.t("mask_hint"))
        else:self.status.set(str(value))
        self.win.after(100,self.poll)
    def point(self,event):
        x,y,w,h=self.rect
        if not x<=event.x<x+w or not y<=event.y<y+h:return None
        return (min(self.mask.width-1,int((event.x-x)*self.mask.width/w)),min(self.mask.height-1,int((event.y-y)*self.mask.height/h)))
    def press(self,event):
        if self.busy:return
        p=self.point(event)
        if p is None:return
        if self.sam_prompt is not None:self.sam_run(p);return
        self.checkpoint();self.previous=p
        stroke(self.mask,p,p,self.radius.get(),self.mode.get()=="keep");self.schedule()
    def move(self,event):
        if self.busy or self.previous is None:return
        p=self.point(event)
        if p is None:self.previous=None;return
        stroke(self.mask,self.previous,p,self.radius.get(),self.mode.get()=="keep");self.previous=p;self.schedule()
    def schedule(self):
        if self.pending is not None:self.win.after_cancel(self.pending)
        self.pending=self.win.after(65,self.render)
    def render(self):
        from PIL import Image,ImageTk,ImageDraw
        self.pending=None
        if self.display.get()=="gray":im=self.mask.convert("RGBA")
        elif self.display.get()=="original":im=self.source
        else:im=masked(self.source,self.mask)
        # Render preview only; edits always affect the source-sized mask.
        im=im.copy();im.thumbnail((max(1,self.canvas.winfo_width()-8),max(1,self.canvas.winfo_height()-8)))
        bg=Image.new("RGBA",im.size,"#eeeeee");draw=ImageDraw.Draw(bg)
        for y in range(0,im.height,12):
            for x in range(0,im.width,12):
                if (x//12+y//12)%2:draw.rectangle((x,y,x+11,y+11),fill="#bbbbbb")
        self.photo=ImageTk.PhotoImage(Image.alpha_composite(bg,im))
        x=(self.canvas.winfo_width()-im.width)//2;y=(self.canvas.winfo_height()-im.height)//2
        self.rect=(x,y,im.width,im.height)
        self.canvas.delete("all");self.canvas.create_image(x,y,image=self.photo,anchor="nw")
    def apply(self):
        if self.busy:return
        self.editor.subject_mask=self.mask.copy();self.editor.schedule();self.cancel()
    def cancel(self):
        if not self.busy:self.win.destroy()
