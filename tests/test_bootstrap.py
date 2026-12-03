import tempfile,unittest
from pathlib import Path
from unittest.mock import Mock
from bootstrap import ensure_environment,ensure_base,VERIFY_BASE,VERIFY_PYTHON

class BootstrapTests(unittest.TestCase):
    def test_reuses_healthy_venv(self):
        with tempfile.TemporaryDirectory() as d:
            # Windows TEMP may use an 8.3 alias; bootstrap resolves its root.
            root=Path(d).resolve();python=root/".venv"/"Scripts"/"python.exe"
            python.parent.mkdir(parents=True);python.touch()
            run=Mock(return_value=0)
            self.assertEqual(ensure_environment(root/".."/root.name,run=run),python)
            run.assert_called_once_with(python,"-c",VERIFY_PYTHON,root=root.resolve(),quiet=True)
            run.reset_mock()
            self.assertFalse(ensure_base(python,root,run))
            run.assert_called_once_with(python,"-c",VERIFY_BASE,root=root,quiet=True)
    def test_repair_installs_only_on_mismatch(self):
        run=Mock(side_effect=[1,0,0,0])
        self.assertTrue(ensure_base("python",Path("."),run))
        self.assertIn("requirements.txt",run.call_args_list[1].args)
        self.assertEqual(run.call_args_list[3].args[1:],("-m","pip","check"))
    def test_incomplete_venv_preserved(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);env=root/".venv";env.mkdir()
            marker=env/"keep";marker.write_text("test")
            run=Mock()
            with self.assertRaises(RuntimeError):ensure_environment(root,run=run)
            self.assertEqual(marker.read_text(),"test")
            run.assert_not_called()
