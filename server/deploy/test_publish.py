#!/usr/bin/env python3
import contextlib
import io
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
from unittest import mock

import publish_latest as publisher


class PublishTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory(prefix="fg-publish-test-")
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)

    def build(self, path=None, content="new"):
        path = path or self.root / "meal"
        path.mkdir(parents=True, mode=0o755)
        path.chmod(0o755)
        (path / "index.html").write_text(content)
        (path / "index.html").chmod(0o644)
        (path / "Build").mkdir(mode=0o755)
        (path / "Build" / "game.wasm").write_text(content)
        (path / "Build" / "game.wasm").chmod(0o644)
        return path

    def test_direct_and_nested_meal_detection(self):
        build = self.build(self.root / "meal" / "meal")
        self.assertEqual(publisher.select_build(str(self.root / "meal")), build)
        self.assertEqual(publisher.select_build(str(build)), build)

    def test_ambiguous_and_missing_build_rejected(self):
        direct = self.build()
        self.build(direct / "meal")
        with self.assertRaises(ValueError):
            publisher.select_build(str(direct))
        with self.assertRaises(ValueError):
            publisher.select_build(str(self.root))

    def test_missing_or_empty_build_rejected(self):
        build = self.build()
        (build / "Build" / "game.wasm").unlink()
        with self.assertRaises(ValueError):
            publisher.validate_tree(build)
        (build / "index.html").unlink()
        with self.assertRaises(ValueError):
            publisher.validate_tree(build)

    def test_symlink_file_directory_and_ancestor_rejected(self):
        build = self.build()
        outside = self.root / "outside"
        outside.mkdir()
        link = build / "link"
        link.symlink_to(outside, target_is_directory=True)
        with self.assertRaises(ValueError):
            publisher.validate_tree(build)
        link.unlink()
        link.symlink_to(build / "index.html")
        with self.assertRaises(ValueError):
            publisher.validate_tree(build)
        link.unlink()
        alias = self.root / "alias"
        alias.symlink_to(build, target_is_directory=True)
        with self.assertRaises(ValueError):
            publisher.select_build(str(alias))

    def test_hardlinks_special_files_database_and_hidden_files_rejected(self):
        build = self.build()
        extra = build / "extra"
        os.link(build / "index.html", extra)
        with self.assertRaises(ValueError):
            publisher.validate_tree(build)
        extra.unlink()
        os.mkfifo(extra)
        with self.assertRaises(ValueError):
            publisher.validate_tree(build)
        extra.unlink()
        for name in ["state.db", "save.sqlite", ".env", "bad\\name", "bad\nname"]:
            path = build / name
            path.write_text("deny")
            with self.assertRaises(ValueError):
                publisher.validate_tree(build)
            path.unlink()
        (build / "api").mkdir()
        with self.assertRaises(ValueError):
            publisher.validate_tree(build)

    def test_traversal_and_stage_injection_rejected(self):
        self.build()
        with self.assertRaises(ValueError):
            publisher.safe_path(self.root / "meal" / "..")
        for value in ["../fg-api", "/var/lib/fg-api", "upload-good;touch bad", "upload-x", "upload-../../state.db"]:
            with self.assertRaises(ValueError):
                publisher.stage_path(value)

    def test_mounts_and_bounds_rejected(self):
        build = self.build()
        with mock.patch.object(publisher, "mount_paths", return_value=[build / "Build"]):
            with self.assertRaises(ValueError):
                publisher.validate_tree(build)
        with mock.patch.object(publisher, "MAX_BYTES", 1):
            with self.assertRaises(ValueError):
                publisher.validate_tree(build)

    def test_directory_scan_errors_are_not_silently_skipped(self):
        build = self.build()
        def failed_walk(root, **options):
            options["onerror"](PermissionError("unreadable build directory"))
            return iter(())
        with mock.patch.object(publisher.os, "walk", side_effect=failed_walk):
            with self.assertRaises(PermissionError):
                publisher.validate_tree(build)

    def test_dry_run_never_invokes_network_or_processes(self):
        build = self.build()
        with mock.patch.object(publisher.subprocess, "run") as execute, contextlib.redirect_stdout(io.StringIO()) as output:
            self.assertEqual(publisher.main(["--source", str(build)]), 0)
            execute.assert_not_called()
            self.assertIn("DRY RUN", output.getvalue())

    def test_both_confirmation_flags_required(self):
        for args in [["--deploy"], ["--confirm-latest-only"], ["--receive-prepare"], ["--receive-publish", "upload-abcdefgh"], ["--host", "-oProxyCommand=bad"]]:
            with mock.patch.object(publisher.subprocess, "run") as execute, contextlib.redirect_stderr(io.StringIO()):
                with self.assertRaises(SystemExit):
                    publisher.main(args)
                execute.assert_not_called()

    def test_missing_binary_and_failed_upload_do_not_retry(self):
        with mock.patch.object(publisher.shutil, "which", return_value=None):
            with self.assertRaises(ValueError):
                publisher.require_binary("rsync")
        build = self.build()
        prepared = subprocess.CompletedProcess([], 0, stdout="upload-abcdefgh\n")
        with mock.patch.object(publisher.subprocess, "run", side_effect=[prepared, subprocess.CalledProcessError(1, "rsync")]) as execute:
            with self.assertRaises(subprocess.CalledProcessError):
                publisher.deploy(build, "giftshop")
            self.assertEqual(execute.call_count, 2)

    def test_fixed_destination_and_source_traversal(self):
        self.assertEqual(publisher.TARGET, Path("/var/www/pages.eli.gift/fg"))
        self.assertEqual(publisher.STAGING, Path("/var/lib/fg-publish"))
        build = self.build()
        with mock.patch.object(publisher.subprocess, "run") as execute:
            with self.assertRaises(ValueError):
                publisher.main(["--source", str(build / ".." / "meal")])
            execute.assert_not_called()

    def test_upload_finishes_before_publish(self):
        build = self.build()
        prepared = subprocess.CompletedProcess([], 0, stdout="upload-abcdefgh\n")
        with mock.patch.object(publisher, "require_binary"), mock.patch.object(
            publisher.subprocess, "run", return_value=prepared
        ) as execute:
            publisher.deploy(build, "giftshop")
        self.assertEqual(execute.call_count, 3)
        commands = [call.args[0] for call in execute.call_args_list]
        self.assertIn("--receive-prepare", commands[0][-1])
        self.assertEqual(commands[1][0], "rsync")
        self.assertEqual(commands[1][-1], "giftshop:/var/lib/fg-publish/upload-abcdefgh/build/")
        self.assertNotIn("--delete", commands[1])
        self.assertIn("--receive-publish upload-abcdefgh", commands[2][-1])

    def test_fixed_destination_and_source_traversal(self):
        self.assertEqual(publisher.TARGET, Path("/var/www/pages.eli.gift/fg"))
        self.assertEqual(publisher.STAGING, Path("/var/lib/fg-publish"))
        build = self.build()
        with mock.patch.object(publisher.subprocess, "run") as execute:
            with self.assertRaises(ValueError):
                publisher.main(["--source", str(build / ".." / "meal")])
            execute.assert_not_called()

    def test_upload_finishes_before_publish(self):
        build = self.build()
        prepared = subprocess.CompletedProcess([], 0, stdout="upload-abcdefgh\n")
        with mock.patch.object(publisher, "require_binary"), mock.patch.object(
            publisher.subprocess, "run", return_value=prepared
        ) as execute:
            publisher.deploy(build, "giftshop")
        self.assertEqual(execute.call_count, 4)
        commands = [call.args[0] for call in execute.call_args_list]
        self.assertEqual(commands[0][0], "node")
        self.assertTrue(commands[0][1].endswith("prepare_build.cjs"))
        self.assertIn("--receive-prepare", commands[1][-1])
        self.assertIn("--reuid=1000", commands[1][-1])
        self.assertEqual(commands[2][0], "rsync")
        self.assertEqual(commands[2][-1], "giftshop:/var/lib/fg-publish/upload-abcdefgh/build/")
        self.assertNotIn("--delete", commands[2])
        self.assertIn("--receive-publish upload-abcdefgh", commands[3][-1])

    def test_target_requires_private_ancestry(self):
        build = self.build()
        with self.assertRaises(ValueError):
            publisher.safe_path(build, trusted=True)

    @unittest.skipUnless(shutil.which("rsync"), "rsync is required for local replacement test")
    def test_local_publish_only_deletes_within_marked_target(self):
        target = self.build(self.root / "site" / "fg", "old")
        sibling = self.root / "site" / "unrelated.txt"
        sibling.write_text("keep")
        database = self.root / "state.db"
        database.write_text("keep database")
        (target / "old-file.js").write_text("old")
        (target / "old-file.js").chmod(0o644)
        (target / publisher.MARKER).write_text(publisher.MARKER_CONTENT)
        (target / publisher.MARKER).chmod(0o644)
        staging = self.root / "staging"
        staging.mkdir(mode=0o700)
        upload = staging / "upload-abcdefgh"
        upload.mkdir(mode=0o700)
        self.build(upload / "build")
        original_safe_path = publisher.safe_path
        def temp_safe_path(path, trusted=False):
            return original_safe_path(path, trusted=False)
        with mock.patch.object(publisher, "TARGET", target), mock.patch.object(publisher, "STAGING", staging), mock.patch.object(publisher, "safe_path", side_effect=temp_safe_path):
            publisher.publish(upload.name)
        self.assertEqual((target / "index.html").read_text(), "new")
        self.assertFalse((target / "old-file.js").exists())
        self.assertTrue((target / publisher.MARKER).exists())
        self.assertFalse(upload.exists())
        self.assertEqual(sibling.read_text(), "keep")
        self.assertEqual(database.read_text(), "keep database")

    def test_unmarked_or_symlink_target_never_runs_rsync(self):
        target = self.build()
        original_safe_path = publisher.safe_path
        def temp_safe_path(path, trusted=False):
            return original_safe_path(path, trusted=False)
        with mock.patch.object(publisher, "TARGET", target), mock.patch.object(publisher, "safe_path", side_effect=temp_safe_path), mock.patch.object(publisher.subprocess, "run") as execute:
            with self.assertRaises(FileNotFoundError):
                publisher.validate_target()
            (target / publisher.MARKER).symlink_to(target / "index.html")
            with self.assertRaises(ValueError):
                publisher.validate_target()
            execute.assert_not_called()


if __name__ == "__main__":
    unittest.main()
