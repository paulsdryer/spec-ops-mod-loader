# Build and verify version 1.0.20

Use a fresh extraction on 64-bit Windows. Preserve paths and line endings. No game installation, administrator privileges, network access during compilation or pip packages are required.

## Inputs

- .NET Framework 4.8 with the C# compiler at `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`. The comparison used compiler file version 14.8.10001.0.
- A normal Python 3.12 installation for running the build scripts. Tested with 3.12.14.
- The official [Python 3.13.13 Windows embeddable package for x64](https://www.python.org/ftp/python/3.13.13/python-3.13.13-embed-amd64.zip) for the distributed runtime. Keep this download zipped. The build checks its SHA-256 before extraction.

```text
8766a8775746235e23cf5aee5027ab1060bb981d93110577adcf3508aa0cbd55  python-3.13.13-embed-amd64.zip
```

## Steps

1. Place `python-3.13.13-embed-amd64.zip` in the same directory as `build.py`.
2. Open PowerShell there. Use the following command with Python 3.12 on PATH.

```powershell
python -B .\build.py
```

3. The build script stages the Python components and tools, then checks the 579 runtime entries against a pinned digest of the sorted SHA-256 manifest. It embeds that manifest in the launcher as RuntimeHashes and checks all 580 non-launcher files against SHA256SUMS.txt. The resulting archive is Rebuilt 1.0.20.zip. Use a fresh extraction for another run.

## Optional comparison with the original ZIP

If the original upload is available locally, pass its path as the argument. This reads both archives without starting the game or loader.

```powershell
python -B .\verify.py "C:\Review\Spec Ops Mod Loader 1.0.20.zip"
```

RELEASE.sha256 records the reference ZIP digest. SHA256SUMS.txt lists each release file, including Spec Ops Mod Loader.exe.

The comparison checks the reference ZIP, every reference file hash and both file lists. It compares the extracted bytes of each file. ZIP timestamps and compression can vary. The .NET Framework compiler generates a fresh PE timestamp and module version ID. The ID appears in the GUID heap and in a compiler-generated type name. The verifier checks the two copies agree in each executable and reports failure for any other byte difference. Other compiler versions may produce a different layout.

## Maintainer release

In a separate fresh copy, run `python -B .\build.py --release` to create the distribution ZIP and replace the two reference checksum files in that copy. Publish those checksums with the corresponding source. Keep the reference checksums unchanged when verifying a release.

