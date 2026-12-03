import unittest
from unittest.mock import patch
from pathlib import Path
import tempfile
import updater

class UpdateTests(unittest.TestCase):
    def test_remote_head(self):
        sha="a"*40
        self.assertEqual(updater.parse_head(sha+"\trefs/heads/main"),sha)
        for value in ("wrong",sha+" refs/heads/dev",sha+" refs/heads/main extra"):
            with self.assertRaises(ValueError):updater.parse_head(value)

    def test_not_clone(self):
        with tempfile.TemporaryDirectory() as t:
            with self.assertRaises(ValueError):updater.checkout(t)

    def test_local_edits_rejected(self):
        with tempfile.TemporaryDirectory() as t:
            root=Path(t)
            (root/".git").mkdir()
            with patch.object(updater,"git",return_value=" M studio.py"):
                with self.assertRaises(ValueError):updater.clean(root)

    def test_fast_forward_guard(self):
        local,target="a"*40,"b"*40
        with patch.object(updater,"git",return_value="") as run:
            updater.require_fast_forward("root",local,target)
            run.assert_called_once_with("root","merge-base","--is-ancestor",local,target)
        with patch.object(updater,"git",side_effect=RuntimeError("not ancestor")):
            with self.assertRaisesRegex(ValueError,"fresh verified clone"):
                updater.require_fast_forward("root",local,target)

    def test_allowed_origins_share_repository(self):
        self.assertEqual(updater.ALLOWED_ORIGINS,(updater.REMOTE,updater.REMOTE[:-4],f"git@github.com:{updater.REPOSITORY}.git"))
        self.assertNotIn("https://example.com/repo.git",updater.ALLOWED_ORIGINS)

    def test_source_validation(self):
        for value in ("owner/project","https://github.com/owner/project.git"," https://github.com/owner/project/ "):
            self.assertEqual(updater.normalize_source(value),"owner/project")
        for value in ("http://github.com/owner/project","https://evil.test/o/r","https://github.com/o/r?x=1","o/../r","-o/r","o/..","o/r;cmd","file:///tmp/x","https://user@github.com/o/r"):
            with self.assertRaises(ValueError):updater.normalize_source(value)

    def test_source_preference_and_auto_reset(self):
        with tempfile.TemporaryDirectory() as t:
            path=Path(t)/"settings"/"auto.txt"
            with patch.object(updater,"settings_path",return_value=path):
                self.assertEqual(updater.load_source(),updater.REPOSITORY)
                updater.save_auto(True)
                self.assertEqual(updater.save_source("owner/project"),"owner/project")
                self.assertEqual(updater.load_source(),"owner/project")
                self.assertFalse(updater.auto_enabled())
                with patch.object(updater,"checkout",return_value="a"*40),patch.object(updater,"git",return_value="b"*40+"\trefs/heads/main") as run:
                    self.assertEqual(updater.check("root"),("a"*40,"b"*40))
                    run.assert_called_once_with("root","ls-remote","--exit-code","https://github.com/owner/project.git","refs/heads/main")
                updater.source_path().write_text("invalid",encoding="utf-8")
                with self.assertRaises(ValueError):updater.load_source()

    def test_auto_preference(self):
        with tempfile.TemporaryDirectory() as t:
            path=Path(t)/"settings"/"auto.txt"
            with patch.object(updater,"settings_path",return_value=path):
                self.assertFalse(updater.auto_enabled())
                updater.save_auto(True)
                self.assertTrue(updater.auto_enabled())
                updater.save_auto(False)
                self.assertFalse(updater.auto_enabled())
