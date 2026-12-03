"""Library workspace: shared state, layout and focused action groups."""
import os, queue, tkinter as tk
from pathlib import Path
from core.catalog.library import Library
import json
from core.catalog.library_tracking import Favorites
from ui.workspace_layout import build_workspace
from ui.catalog_actions import CatalogActions
from ui.resource_actions import ResourceActions
from ui.overframe_actions import OverframeActions
from ui.package_actions import PackageActions
from ui.library_view import LibraryView
from ui.workspace_jobs import WorkspaceJobs

class Workspace(CatalogActions, ResourceActions, OverframeActions, PackageActions, LibraryView, WorkspaceJobs):
    def __init__(self,parent,t,root,allowed,open_editor):
        self.parent,self.t,self.root,self.allowed,self.open_editor=parent,t,root,allowed,open_editor
        self.busy=False;self.texture_open=False;self.events=queue.Queue()
        self.direct_status=None
        self.registry_snapshot=None
        data=Path(os.environ.get("LOCALAPPDATA") or Path.home()/".local/share")/"VHStudioArt"/"library"
        self.lib=None
        self.status=tk.StringVar(value=t("library_hint"))
        try:self.lib=Library(data)
        except Exception as e:self.status.set(t("editor_error",error=str(e)))
        self.favorites=None
        self.mod_index={};self.mod_root=None
        try:self.favorites=Favorites(data/"favorites.json")
        except Exception as e:self.status.set(t("editor_error",error=str(e)))
        build_workspace(self)
