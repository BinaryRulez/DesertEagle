# Publishing DesertEagle on winget

Once the package is accepted into the official repository, anyone can run:

```powershell
winget install BinaryRulez.DesertEagle
winget upgrade BinaryRulez.DesertEagle
winget uninstall BinaryRulez.DesertEagle
```

## First submission (once, by hand)

1. Publish a first release (Actions → Release → Run workflow, version `1.0.0`).
2. Install Microsoft's official tool: `winget install Microsoft.WingetCreate`.
3. Run the wizard. It reads the executable, computes the SHA256 and asks a few questions:

   ```powershell
   wingetcreate new https://github.com/BinaryRulez/DesertEagle/releases/download/v1.0.0/DesertEagle.exe
   ```

   Use the files in this folder as a reference for the answers: installer type `exe`,
   scope `user`, silent switch `--silent`, `ProductCode` = `DesertEagle`.
4. Accept the submission: `wingetcreate` opens a pull request on
   [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs). Automated checks
   (including an antivirus scan) and then a reviewer validate it, usually within a few days.

## Later versions (automatic)

The `winget` job in `.github/workflows/release.yml` submits every new release to winget,
**provided** you add a `WINGET_TOKEN` secret to the repository
(Settings → Secrets and variables → Actions): a classic GitHub token with the
`public_repo` scope. Without this secret, the job does nothing.

## Note

Because the executable is not code-signed, winget validation may take longer, and
SmartScreen will keep showing a warning on first launch until the executable
builds up reputation.
