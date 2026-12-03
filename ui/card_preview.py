"""Selected-card preview with bounded worker and stale-selection rejection."""
import queue,threading
from tkinter import ttk
import tkinter as tk
from PIL import Image,ImageTk
from core.resources.asset_reader import roots
from core.resources.thumbnails import selected_card_image

class CardPreview:
    def __init__(self,parent,workspace,category):
        self.ws,self.category=workspace,category
        self.frame=ttk.LabelFrame(parent,text=workspace.t("selected_card_preview"),padding=10)
        self.title=ttk.Label(self.frame,wraplength=330,font=("Segoe UI",12,"bold"));self.title.pack(fill="x")
        self.meta=ttk.Label(self.frame,wraplength=330);self.meta.pack(fill="x",pady=(0,6))
        self.picture=ttk.Label(self.frame,anchor="center");self.picture.pack(fill="both",expand=True)
        self.status=ttk.Label(self.frame,wraplength=330);self.status.pack(fill="x",pady=5)
        self.open_button=ttk.Button(self.frame,text=workspace.t("open_overframe"),command=self.open_editor)
        self.open_button.pack(fill="x",pady=3)
        self.copy_error_button=ttk.Button(self.frame,text=workspace.t("copy_preview_error"),command=self.copy_error,state="disabled")
        self.copy_error_button.pack(fill="x",pady=3)
        ttk.Button(self.frame,text=workspace.t("textures"),command=lambda:workspace.preview(category)).pack(fill="x")
        self.events=queue.Queue();self.generation=0;self.inflight=False;self.pending=None
        self.image=None;self.photo=None;self.row=None;self.alive=True
        self.clear()
        self.timer=self.frame.after(80,self.tick)
        self.frame.bind("<Destroy>",self.destroyed,add="+")
    def destroyed(self,event):
        if event.widget is self.frame:
            self.alive=False
            if self.timer is not None:self.frame.after_cancel(self.timer)
    def clear(self):
        self.generation+=1;self.pending=None;self.image=None;self.photo=None;self.row=None
        self.error_detail=None;self.copy_error_button.configure(state="disabled")
        self.picture.configure(image="")
        self.title.configure(text="");self.meta.configure(text="")
        self.status.configure(text=self.ws.t("preview_select_card"))
        self.open_button.configure(state="disabled")
    def selection_changed(self):
        self.clear()
        selected=self.ws.tables[self.category].selection()
        if len(selected)!=1:
            if selected:self.status.configure(text=self.ws.t("preview_multiple"))
            return
        index=int(selected[0]);rows=self.ws.views.get(self.category,[])
        if not 0<=index<len(rows):return
        row=rows[index]
        if not row.get("card"):return
        self.row=row
        self.title.configure(text=row["name"])
        self.meta.configure(text="ID "+row["id"]+" · "+row["bundle"])
        self.status.configure(text=self.ws.t("preview_reading"))
        self.pending=(self.generation,self.ws.lib,row,tuple(roots()))
    def tick(self):
        self.timer=None
        if not self.alive:return
        try:
            generation,image,error=self.events.get_nowait();self.inflight=False
            if generation==self.generation:
                self.image=image
                if image is None:
                    self.error_detail=f"{self.row['bundle']} / {self.row['id']}: {error}" if self.row else str(error)
                    self.status.configure(text=self.ws.t("preview_failed_reason",error=str(error)[:320]))
                    self.copy_error_button.configure(state="normal")
                else:
                    thumb=image.copy();thumb.thumbnail((360,420),Image.Resampling.LANCZOS)
                    self.photo=ImageTk.PhotoImage(thumb,master=self.frame)
                    self.picture.configure(image=self.photo)
                    self.status.configure(text=f"{image.width} × {image.height}")
                    self.open_button.configure(state="normal")
        except queue.Empty:pass
        if self.pending and not self.inflight and self.ws.ready():
            generation,lib,row,locations=self.pending;self.pending=None;self.inflight=True
            def work():
                try:image=selected_card_image(lib,row,locations);error=None
                except Exception as exc:image=None;error=type(exc).__name__+": "+str(exc)
                self.events.put((generation,image,error))
            threading.Thread(target=work,daemon=True).start()
        self.timer=self.frame.after(80,self.tick)
    def copy_error(self):
        if self.error_detail:
            self.frame.clipboard_clear();self.frame.clipboard_append(self.error_detail)

    def open_editor(self):
        if not self.ws.ready() or self.row is None or self.image is None:return
        self.ws.open_editor(dict(self.row["card"]),self.image.copy(),auto_frame=not self.row.get("package"))
