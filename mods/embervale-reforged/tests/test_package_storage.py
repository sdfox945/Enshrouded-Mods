"""Temporary packaging fixtures. No build, game, SDK download, release, or launcher required."""
from pathlib import Path
import hashlib
import json
import shutil
import subprocess
import tempfile
import unittest
import zipfile

PROJECT = Path(__file__).resolve().parents[1]
SHELL = shutil.which("pwsh")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


@unittest.skipUnless(SHELL, "PowerShell 7 required")
class Packaging(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name).resolve()
        self.mod = self.root/"mods/embervale-reforged"
        self.scripts = self.mod/"scripts"
        self.scripts.mkdir(parents=True)
        for name in ("build.ps1","package-files.ps1","package-windows.ps1"):
            shutil.copyfile(PROJECT/"scripts"/name,self.scripts/name)
        (self.scripts/"kiln-dependencies.json").write_text('{"version":"test"}')
        (self.scripts/"get-kiln-sdk.ps1").write_text("param([string]$AssetDirectory)")
        self.out = self.root/"output"
        self.payload = self.mod/"src/bin/Release/test"
        self.payload.mkdir(parents=True)
        (self.root/"LICENSE").write_bytes(b"test license")
        (self.mod/"src/EmbervaleReforged.csproj").write_text(
            "<Project><PropertyGroup><Version>0.8.0-dev.1</Version></PropertyGroup></Project>")
        self.manifest = self.payload/"kiln.mod.json"
        self.manifest.write_text(json.dumps(dict(id="embervale-reforged",version="0.8.0-dev.1",side="both",
                                                 clients="mod",entryAssembly="EmbervaleReforged.dll")))
        for name in ("EmbervaleReforged.dll","EmbervaleReforged.pdb","assets/cooked/test.bin",
                     "assets/assets.json","assets/cook.json","blocks/ember-crucible.json"):
            file=self.payload/name
            file.parent.mkdir(parents=True,exist_ok=True)
            file.write_bytes(name.encode())
        # Simulate exactly the SDK item list, including a first-run CLI notice.
        self.dotnet = self.root/"dotnet.ps1"
        self.dotnet.write_text("""
if ('-getItem:_KilnModFile' -notin $args -or '-t:Build;_KilnModFiles' -notin $args) {throw "SDK query missing"}
$global:LASTEXITCODE=0
$bin=(Resolve-Path 'bin/Release/test').Path
Write-Output "First run"
@{Properties=@{TargetDir=$bin}; Items=@{_KilnModFile=@(Get-ChildItem $bin -Recurse -File |
  ForEach-Object { @{FullPath=$_.FullName; Extension=$_.Extension} })}} | ConvertTo-Json -Depth 6
""")
        self.kiln = self.out/"embervale-reforged-0.8.0-dev.1.kiln"
        self.bundle = self.out/"embervale-reforged-0.8.0-dev.1-windows-x64.zip"
        self.sums = self.out/"embervale-reforged-0.8.0-dev.1-SHA256SUMS.txt"

    def invoke(self,build,success=True):
        args = [SHELL,"-NoProfile","-NonInteractive","-File",
                self.scripts/("build.ps1" if build else "package-windows.ps1"),
                "-ArtifactsDirectory",self.out]
        if build:
            args += ["-DotNet",self.dotnet,"-ManagedOnly"]
        result=subprocess.run(args,cwd=self.root,capture_output=True,text=True,timeout=60)
        self.assertEqual(result.returncode==0, success, result.stdout+result.stderr)
        return result.stdout+result.stderr

    def native(self):
        home=self.out/"kiln/native/ember-crucible-native"
        home.mkdir(parents=True)
        shutil.copy(PROJECT/"src/native/native.json",home)
        shutil.copy(self.root/"LICENSE",home)
        (home/"ember-crucible-native.dll").write_bytes(b"fixture")
        return home

    def test_managed_and_wrapper(self):
        old=self.out/"staging-historical"
        old.mkdir(parents=True)
        (old/"evidence").write_bytes(b"retained")
        self.invoke(True)
        self.assertEqual([old],list(self.out.glob("staging-*")))
        self.assertTrue((self.payload/"EmbervaleReforged.pdb").exists())
        with zipfile.ZipFile(self.kiln) as archive:
            self.assertIsNone(archive.testzip())
            self.assertEqual(set(archive.namelist()),{"LICENSE","EmbervaleReforged.dll","kiln.mod.json",
                "assets/assets.json","assets/cook.json","blocks/ember-crucible.json"})
        home=self.native()
        self.invoke(False)
        with zipfile.ZipFile(self.bundle) as package:
            self.assertEqual(len(package.namelist()),4)
            self.assertEqual(package.read("kiln/mods/"+self.kiln.name),self.kiln.read_bytes())
            for file in home.iterdir():
                self.assertEqual(package.read(file.relative_to(self.out).as_posix()),file.read_bytes())
        self.assertFalse(list(self.out.glob("*.tmp")))
        lines=self.sums.read_text().splitlines()
        self.assertEqual(len(lines),5)
        for line in lines:
            sha,relative=line.split("  ")
            self.assertEqual(sha,digest(self.out/relative))
        pins={p:digest(p) for p in self.out.rglob("*") if p.is_file()}
        self.invoke(False,False)
        self.invoke(True,False)
        self.assertEqual(pins,{p:digest(p) for p in self.out.rglob("*") if p.is_file()})

    def test_failed_managed_retains_unpublished_stage(self):
        self.manifest.write_text('{"id":"other"}')
        self.invoke(True,False)
        self.assertFalse(self.kiln.exists())
        self.assertEqual(len(list(self.out.glob("staging-*/managed.kiln"))),1)

    def test_failed_zip_retains_diagnostic_and_deployed_inputs(self):
        self.invoke(True)
        home=self.native()
        # A missing member after wrapper validation leaves a diagnostic ZIP.
        wrapper=self.scripts/"package-windows.ps1"
        content=wrapper.read_text()
        wrapper.write_text(content.replace("$expected=New-ReforgedVerifiedArchive",
            "$files['missing']='missing-fixture-file'\n    $expected=New-ReforgedVerifiedArchive"))
        self.invoke(False,False)
        self.assertTrue(self.kiln.exists() and (home/"native.json").exists())
        self.assertEqual(len(list(self.out.glob("package-*.tmp"))),1)
        self.assertFalse(self.bundle.exists() or self.sums.exists())

    def test_wrong_component_or_license_refused(self):
        self.invoke(True)
        home=self.native()
        (home/"LICENSE").write_text("incorrect license")
        self.invoke(False,False)
        shutil.copy(self.root/"LICENSE",home)
        (home/"native.json").write_text('{"id":"ember-crucible-native","version":"0.2.1"}')
        self.invoke(False,False)
        self.assertFalse(self.bundle.exists())


if __name__=="__main__":
    unittest.main(verbosity=2)

