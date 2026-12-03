"""Scrollable tools and a visual selector for the existing frame library."""
import tkinter as tk
from tkinter import ttk
from core.imaging.compositor import load_image

def scroll_tools(notebook,title):
    tab=ttk.Frame(notebook)
    notebook.add(tab,text=title)
    canvas=tk.Canvas(tab,highlightthickness=0,bg=ttk.Style(tab).lookup("TFrame","background") or "#eeeeee")
    scrollbar=ttk.Scrollbar(tab,orient="vertical",command=canvas.yview)
    scrollbar.pack(side="right",fill="y")
    canvas.pack(side="left",fill="both",expand=True)
    canvas.configure(yscrollcommand=scrollbar.set)
    inner=ttk.Frame(canvas,padding=10)
    window=canvas.create_window(0,0,anchor="nw",window=inner)
    inner.bind("<Configure>",lambda _:canvas.configure(scrollregion=canvas.bbox("all")))
    canvas.bind("<Configure>",lambda event:canvas.itemconfigure(window,width=event.width))
    # Scrollbar always works; wheel over the canvas also scrolls the panel.
    def wheel(event):
        direction=-1 if getattr(event,"num",None)==4 or getattr(event,"delta",0)>0 else 1
        canvas.yview_scroll(direction*3,"units")
        return "break"
    for event in ("<MouseWheel>","<Button-4>","<Button-5>"):canvas.bind(event,wheel)
    return inner

class FrameGallery:
    def __init__(self,editor):
        from PIL import Image,ImageTk
        self.editor,self.t=editor,editor.t
        self.win=tk.Toplevel(editor.parent);self.win.title(self.t("frame_gallery"))
        self.win.geometry("910x620");self.win.minsize(520,400)
        self.win.transient(editor.parent.winfo_toplevel());self.win.grab_set()
        self.win.protocol("WM_DELETE_WINDOW",self.close)
        self.chosen=tk.StringVar(value=editor.style)
        self.mode=tk.StringVar(value="all");self.pending=None
        self.photos=[];self.tiles=[]
        toolbar=ttk.Frame(self.win,padding=10);toolbar.pack(fill="x")
        for key,value in (("frames_all","all"),("frames_standard","standard"),("frames_gradient","gradient")):
            ttk.Radiobutton(toolbar,text=self.t(key),value=value,variable=self.mode,command=self.refresh).pack(side="left",padx=5)
        self.canvas=tk.Canvas(self.win,highlightthickness=0)
        scroll=ttk.Scrollbar(self.win,orient="vertical",command=self.canvas.yview);scroll.pack(side="right",fill="y")
        bottom=ttk.Frame(self.win,padding=10);bottom.pack(side="bottom",fill="x")
        ttk.Button(bottom,text=self.t("frame_use_selected"),command=self.apply).pack(side="right")
        ttk.Button(bottom,text=self.t("mask_cancel"),command=self.close).pack(side="right",padx=6)
        ttk.Label(bottom,textvariable=self.chosen).pack(side="left")
        self.canvas.pack(fill="both",expand=True)
        self.canvas.configure(yscrollcommand=scroll.set)
        self.pane=ttk.Frame(self.canvas,padding=10)
        self.canvas.create_window(0,0,window=self.pane,anchor="nw")
        self.pane.bind("<Configure>",lambda _:self.canvas.configure(scrollregion=self.canvas.bbox("all")))
        self.refresh()
    def refresh(self):
        from PIL import Image,ImageTk
        if self.pending is not None:self.win.after_cancel(self.pending);self.pending=None
        for child in self.pane.winfo_children():child.destroy()
        self.photos=[];self.tiles=[]
        mode=self.mode.get()
        keys=[k for k in sorted(self.editor.frame_paths) if mode=="all" or (k.startswith("OfGradient")==(mode=="gradient"))]
        keys=["",*keys];self.todo=iter(enumerate(keys))
        self.canvas.yview_moveto(0)
        self.populate()
    def populate(self):
        from PIL import Image,ImageTk
        self.pending=None
        for _ in range(4):
            item=next(self.todo,None)
            if item is None:return
            i,key=item
            cell=ttk.Frame(self.pane,padding=5);cell.grid(row=i//5,column=i%5,sticky="n")
            caption=self.t("no_frame") if not key else key
            button=ttk.Radiobutton(cell,text=caption,variable=self.chosen,value=key,compound="top",style="Toolbutton")
            if key:
                try:
                    im=load_image(self.editor.frame_paths[key],True)
                    im.thumbnail((112,160),Image.Resampling.LANCZOS)
                    photo=ImageTk.PhotoImage(im);self.photos.append(photo)
                    button.configure(image=photo)
                except Exception:button.configure(state="disabled")
            button.pack(fill="x")
            self.tiles.append(button)
        self.pending=self.win.after(15,self.populate)
    def apply(self):
        key=self.chosen.get()
        if key and key not in self.editor.frame_paths:return
        if self.editor.set_frame(key):self.close()
    def close(self):
        if self.pending is not None:self.win.after_cancel(self.pending)
        self.win.destroy()
