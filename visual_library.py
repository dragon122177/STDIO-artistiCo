"""Paged visual library; the existing Treeview remains the selection authority."""
import math,queue,threading
import tkinter as tk
from tkinter import ttk
from core.resources.thumbnails import thumbnail

TILE_W,TILE_H=150,242
PAGE_SIZE=48

def visible_indices(count,columns,top,height):
    columns=max(1,columns)
    start=max(0,math.floor(top/TILE_H))*columns
    end=min(count,max(0,math.ceil((top+max(1,height))/TILE_H))*columns)
    return list(range(min(start,count),end))

def selected_indices(current,index,anchor,control=False,shift=False):
    if shift and anchor is not None:
        group=set(range(min(index,anchor),max(index,anchor)+1))
        return (set(current)|group if control else group),anchor
    if control:return set(current)^{index},index
    return {index},index

class Gallery:
    def __init__(self,parent,tree,t,ready,open_card):
        self.tree,self.t,self.ready,self.open_card=tree,t,ready,open_card
        self.frame=ttk.Frame(parent)
        self.canvas=tk.Canvas(self.frame,highlightthickness=0,takefocus=True,bg="#151b22")
        scroll=ttk.Scrollbar(self.frame,orient="vertical",command=self.canvas.yview)
        scroll.pack(side="right",fill="y");self.canvas.pack(fill="both",expand=True)
        self.canvas.configure(yscrollcommand=scroll.set)
        self.rows=[];self.locations=();self.lib=None;self.generation=0
        self.columns=1;self.photos={};self.failed=set();self.tiles={}
        self.anchor=None;self.focus_index=None
        self.events=queue.Queue();self.inflight=False;self.alive=True
        self.canvas.bind("<Configure>",self.resize)
        self.canvas.bind("<Button-1>",self.click)
        self.canvas.bind("<Double-1>",self.double)
        for name in ("<MouseWheel>","<Button-4>","<Button-5>"):self.canvas.bind(name,self.wheel)
        self.canvas.bind("<KeyPress>",self.key)
        self.tree.bind("<<TreeviewSelect>>",lambda _:self.highlight(),add="+")
        self.frame.bind("<Destroy>",self.destroyed,add="+")
        self.timer=self.frame.after(60,self.tick)

    def destroyed(self,event):
        if event.widget is self.frame:
            self.alive=False
            if self.timer is not None:
                try:self.frame.after_cancel(self.timer)
                except tk.TclError:pass

    def reset(self,lib,rows,locations):
        self.generation+=1
        self.lib=lib;self.rows=list(rows[:PAGE_SIZE]);self.locations=tuple(locations)
        self.photos={};self.failed=set();self.anchor=None;self.focus_index=None
        self.canvas.yview_moveto(0);self.layout()

    def resize(self,event):
        columns=max(1,event.width//TILE_W)
        if columns!=self.columns:self.layout()

    def layout(self):
        self.columns=max(1,self.canvas.winfo_width()//TILE_W)
        self.canvas.delete("all");self.tiles={}
        height=math.ceil(len(self.rows)/self.columns)*TILE_H
        self.canvas.configure(scrollregion=(0,0,self.columns*TILE_W,max(height,1)))
        if not self.rows:
            self.canvas.create_text(12,15,anchor="nw",text=self.t("gallery_empty"),fill="#9ba9b8");return
        for i,row in enumerate(self.rows):
            x=(i%self.columns)*TILE_W;y=(i//self.columns)*TILE_H
            tag="tile"+str(i)
            box=self.canvas.create_rectangle(x+4,y+4,x+TILE_W-4,y+TILE_H-4,fill="#232d38",outline="#3c4a58",width=1,tags=(tag,))
            photo=self.canvas.create_image(x+TILE_W//2,y+86,image=self.photos.get(i,""),tags=(tag,))
            placeholder=self.canvas.create_text(x+TILE_W//2,y+86,text="" if i in self.photos else self.t("thumbnail_unavailable" if i in self.failed else "gallery_loading"),width=126,justify="center",fill="#aab7c5",tags=(tag,))
            name=row["name"]
            if len(name)>37:name=name[:36]+"…"
            self.canvas.create_text(x+TILE_W//2,y+172,text=("★ " if row.get("favorite") else "")+name,width=136,anchor="n",justify="center",fill="#e9eef5",font=("Segoe UI",9),tags=(tag,))
            self.canvas.create_text(x+TILE_W//2,y+213,text=row["id"],anchor="s",fill="#aab7c5",font=("Segoe UI",8),tags=(tag,))
            state=row.get("registry","")
            if state:self.canvas.create_text(x+TILE_W//2,y+TILE_H-8,text=self.t(state),width=138,anchor="s",justify="center",fill="#aab7c5",font=("Segoe UI",8),tags=(tag,))
            self.tiles[i]=(box,photo,placeholder)
        self.highlight()

    def highlight(self):
        if not self.alive:return
        selected=set(self.tree.selection())
        for i,(box,_,_) in self.tiles.items():
            self.canvas.itemconfigure(box,fill="#254b42" if str(i) in selected else "#232d38",outline="#55c4a0" if str(i) in selected else "#3c4a58",width=2 if str(i) in selected else 1)

    def index_at(self,event):
        x=self.canvas.canvasx(event.x);y=self.canvas.canvasy(event.y)
        col=int(x//TILE_W);row=int(y//TILE_H)
        i=row*self.columns+col
        return i if 0<=col<self.columns and 0<=i<len(self.rows) else None

    def select(self,i,control=False,shift=False):
        if not 0<=i<len(self.rows):return
        current={int(k) for k in self.tree.selection()}
        selected,self.anchor=selected_indices(current,i,self.anchor,control,shift)
        self.tree.selection_set(tuple(str(k) for k in sorted(selected)))
        self.tree.focus(str(i));self.focus_index=i
        self.highlight()

    def click(self,event):
        if not self.ready():return
        self.canvas.focus_set()
        i=self.index_at(event)
        if i is not None:self.select(i,bool(event.state&4),bool(event.state&1))

    def double(self,event):
        if not self.ready():return
        i=self.index_at(event)
        if i is not None:self.select(i);self.open_card()

    def wheel(self,event):
        direction=-1 if getattr(event,"num",None)==4 or getattr(event,"delta",0)>0 else 1
        self.canvas.yview_scroll(direction*3,"units")
        return "break"

    def key(self,event):
        if not self.ready() or not self.rows:return
        i=self.focus_index if self.focus_index is not None else 0
        if event.keysym=="Return":self.select(i);self.open_card();return "break"
        if event.keysym=="space":self.select(i,True);return "break"
        delta={"Left":-1,"Right":1,"Up":-self.columns,"Down":self.columns}.get(event.keysym)
        if delta is None:return
        i=max(0,min(len(self.rows)-1,i+delta))
        self.select(i,bool(event.state&4),bool(event.state&1))
        top=self.canvas.canvasy(0);height=self.canvas.winfo_height()
        y=i//self.columns*TILE_H;total=max(1,math.ceil(len(self.rows)/self.columns)*TILE_H)
        if y<top:self.canvas.yview_moveto(y/total)
        elif y+TILE_H>top+height:self.canvas.yview_moveto(max(0,y+TILE_H-height)/total)
        return "break"

    def tick(self):
        self.timer=None
        if not self.alive:return
        try:
            generation,i,image=self.events.get_nowait()
            self.inflight=False
            if generation==self.generation and i in self.tiles:
                _,photo,placeholder=self.tiles[i]
                if image is None:
                    self.failed.add(i);self.canvas.itemconfigure(placeholder,text=self.t("thumbnail_unavailable"))
                else:
                    from PIL import ImageTk
                    self.photos[i]=ImageTk.PhotoImage(image,master=self.canvas)
                    self.canvas.itemconfigure(photo,image=self.photos[i])
                    self.canvas.itemconfigure(placeholder,text="")
        except queue.Empty:pass
        if not self.inflight and self.lib is not None and self.frame.winfo_ismapped() and self.ready():
            visible=visible_indices(len(self.rows),self.columns,self.canvas.canvasy(0),self.canvas.winfo_height())
            i=next((k for k in visible if k not in self.photos and k not in self.failed),None)
            if i is not None:
                lib,row,locations,generation=self.lib,self.rows[i],self.locations,self.generation
                self.inflight=True
                def work():
                    try:image=thumbnail(lib,row,locations)
                    except Exception:image=None
                    self.events.put((generation,i,image))
                threading.Thread(target=work,daemon=True).start()
        self.timer=self.frame.after(60,self.tick)
