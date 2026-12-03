"""Shared dark palette for the native Tk workspace."""
from tkinter import ttk

def configure_theme(root):
    bg="#1b222b";panel="#242e39";field="#131a22";fg="#e8edf4";muted="#aab7c5";accent="#2e8d72"
    root.configure(background=bg)
    root.option_add("*Menu.background",panel)
    root.option_add("*Menu.foreground",fg)
    root.option_add("*Menu.activeBackground",accent)
    root.option_add("*Menu.activeForeground","#ffffff")
    root.option_add("*Listbox.background",field)
    root.option_add("*Listbox.foreground",fg)
    root.option_add("*Listbox.selectBackground",accent)
    root.option_add("*Listbox.selectForeground","#ffffff")
    root.option_add("*TCombobox*Listbox.background",field)
    root.option_add("*TCombobox*Listbox.foreground",fg)
    style=ttk.Style(root);style.theme_use("clam")
    style.configure(".",background=bg,foreground=fg,font=("Segoe UI",10),bordercolor="#3b4958",lightcolor=panel,darkcolor=field)
    style.configure("TFrame",background=bg)
    style.configure("TLabel",background=bg,foreground=fg)
    style.configure("TLabelframe",background=bg,bordercolor="#3b4958")
    style.configure("TLabelframe.Label",background=bg,foreground=fg)
    for cls in ("TButton","TMenubutton","TNotebook.Tab"):
        style.configure(cls,background=panel,foreground=fg,padding=(9,6))
        style.map(cls,background=[("disabled",bg),("pressed",accent),("active","#344554"),("selected","#354756")],foreground=[("disabled","#758291")])
    style.configure("Primary.TButton",background=accent,foreground="#ffffff")
    style.map("Primary.TButton",background=[("disabled",panel),("active","#38a687")])
    for cls in ("TEntry","TCombobox","TSpinbox"):
        style.configure(cls,fieldbackground=field,foreground=fg,insertcolor=fg,arrowcolor=fg)
        style.map(cls,fieldbackground=[("readonly",field)],foreground=[("readonly",fg),("disabled",muted)])
    style.configure("Treeview",rowheight=28,background=field,fieldbackground=field,foreground=fg)
    style.configure("Treeview.Heading",background=panel,foreground=fg,font=("Segoe UI",10,"bold"))
    style.map("Treeview",background=[("selected","#28584c")],foreground=[("selected","#ffffff")])
    for cls in ("TCheckbutton","TRadiobutton"):
        style.configure(cls,background=bg,foreground=fg,indicatorcolor=field)
        style.map(cls,background=[("active",bg)],indicatorcolor=[("selected",accent)])
    style.configure("TNotebook",background=bg,borderwidth=0)
    style.configure("TPanedwindow",background=bg)
    style.configure("TScrollbar",background=panel,troughcolor=field,arrowcolor=fg)
