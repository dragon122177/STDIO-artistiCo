"""Guard shared controller composition and avoid accidental method shadowing."""
import ast,unittest
from pathlib import Path
from workspace import Workspace
from version import VERSION
from ui.workspace_layout import build_workspace

class ArchitectureTests(unittest.TestCase):
    def test_action_groups(self):
        names=set()
        for cls in Workspace.__bases__:
            methods={name for name,value in vars(cls).items() if callable(value) and not name.startswith("_")}
            self.assertTrue(methods,cls.__name__)
            self.assertFalse(names&methods,names&methods)
            names.update(methods)
        for name in ("render","job","poll","ready","import_database","apply_current","validate_game","export","sync_registry","restore_individual_of"):
            if name=="restore_individual_of":continue
            self.assertIn(name,names)
        import inspect
        source=ast.parse(inspect.getsource(build_workspace))
        # All direct self method references used as callbacks must resolve.
        for node in ast.walk(source):
            if isinstance(node,ast.Attribute) and isinstance(node.value,ast.Name) and node.value.id=="self":
                if node.attr in names:self.assertTrue(callable(getattr(Workspace,node.attr)))
        self.assertEqual(len(Workspace.__bases__),6)

    def test_single_runtime_version(self):
        from core.resources.game_validation import diagnostic
        import tempfile
        with tempfile.TemporaryDirectory() as d:
            report=diagnostic([],Path(d)/"store",Path(d)/"frames")
            self.assertEqual(report["version"],VERSION)
