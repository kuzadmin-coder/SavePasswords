# Portable Password Manager

A small, portable desktop password manager written in C# (.NET 8) with a cross-platform
[Avalonia](https://avaloniaui.net/) UI. Passwords are stored in a single encrypted file
that lives next to the executable, so the whole app can run from a USB stick or any folder.

## Highlights

- **Strong encryption** — AES-256-GCM (authenticated encryption) with keys derived from
  your master password via Argon2id (64 MiB memory, 3 passes, parallelism 4).
- **Portable** — the encrypted vault (`vault.pmv`) is created right beside the executable.
  Copy the published folder anywhere and your data travels with it. Publish as a single,
  self-contained file and the user doesn't even need .NET installed.
- **Structured records** — each credential is *resource name → environment → URL or
  machine → login + password*. The environment is a free-form, extensible label
  (defaults offered: Default, Dev, Stage, Prod — but you can type your own).
- **Russian UI** — the application interface is in Russian.
- **Tree or list view** — browse credentials grouped into a tree by resource (each
  environment is a child), or as a flat searchable list. Toggle from the toolbar.
- **One-click connect** — for a **URL** entry, opens the address in a browser you pick from
  the list of installed browsers; for a **machine** entry, launches an RDP session
  (`mstsc` on Windows, with credentials pre-filled via `cmdkey`).
- **Docked, full-bleed UI** — toolbar on top, status bar at the bottom, resizable
  list/detail split that fills the whole window.
- **Cross-platform** — Windows, Linux and macOS (Avalonia + pure-BCL crypto, no native deps).
  Browser discovery and RDP are richest on Windows; sensible fallbacks elsewhere.
- **No telemetry, no cloud** — everything stays on your machine.

## Solution layout

The code is split into three projects:

```
PasswordManager.sln
├─ src/
│  ├─ PasswordManager.Core/      # No-UI class library: crypto, model, vault logic
│  │  ├─ Crypto/CryptoService.cs        # AES-256-GCM + Argon2id primitives
│  │  ├─ Crypto/EncryptedVaultFile.cs   # On-disk encrypted file format
│  │  ├─ Models/                        # PasswordEntry, VaultData, Environment/Connection enums
│  │  ├─ Services/VaultService.cs       # Create / open / save / lock, atomic writes
│  │  └─ Util/PasswordGenerator.cs      # CSPRNG-based password generator
│  └─ PasswordManager.App/       # Avalonia desktop UI (MVVM)
│     ├─ Services/ConnectionLauncher.cs # Installed-browser discovery, URL + RDP launching
│     ├─ ViewModels/                    # MainWindow / Unlock / Vault view models
│     └─ Views/                         # Matching .axaml views
└─ tests/
   └─ PasswordManager.Tests/     # xUnit tests for the Core library
```

`PasswordManager.App` depends on `PasswordManager.Core`. The Core library has **no UI
dependencies**, so the encryption and storage logic can be reused or tested independently.

## Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

## Build & run

```bash
# from the solution root
dotnet restore
dotnet build
dotnet run --project src/PasswordManager.App
```

## Run the tests

```bash
dotnet test
```

## Publish a portable build

Produce a single self-contained executable that requires no installed .NET runtime:

```bash
# Windows
dotnet publish src/PasswordManager.App -c Release -r win-x64 \
    --self-contained true -p:PublishSingleFile=true -o publish/win-x64

# Linux
dotnet publish src/PasswordManager.App -c Release -r linux-x64 \
    --self-contained true -p:PublishSingleFile=true -o publish/linux-x64

# macOS (Apple Silicon; use osx-x64 for Intel)
dotnet publish src/PasswordManager.App -c Release -r osx-arm64 \
    --self-contained true -p:PublishSingleFile=true -o publish/osx-arm64
```

Copy the resulting `publish/<rid>` folder anywhere. On first launch you set a master
password; the encrypted `vault.pmv` is created in that same folder.

## How the encryption works

1. On save, a fresh random 16-byte **salt** and 12-byte **nonce** are generated.
2. A 256-bit key is derived from your master password and the salt using
   **Argon2id** with a 64 MiB memory cost, 3 passes and parallelism 4.
3. The vault (a JSON list of entries) is encrypted with **AES-256-GCM**, which also
   produces a 128-bit **authentication tag**.
4. Only the salt, nonce, ciphertext and tag (all Base64) are written to `vault.pmv`.
   The master password and the plaintext are **never** written to disk.

On open, the key is re-derived and AES-GCM verifies the tag before decrypting. A wrong
master password (or any tampering with the file) fails authentication and is reported as
an incorrect password — the plaintext is never exposed.

## File format (`vault.pmv`)

```json
{
  "Version": 2,
  "Kdf": "ARGON2ID",
  "Cipher": "AES-256-GCM",
  "Iterations": 3,
  "MemorySizeKb": 65536,
  "Parallelism": 4,
  "Salt": "…base64…",
  "Nonce": "…base64…",
  "CipherText": "…base64…",
  "Tag": "…base64…"
}
```

## Connecting to entries

Press the connect button in the detail panel:

- **URL entries** open in the browser selected in the *Browser* dropdown. The dropdown is
  populated from the system's installed browsers (Windows: `HKLM/HKCU\SOFTWARE\Clients\
  StartMenuInternet`); "Default browser" uses the OS default. If the address has no scheme,
  `https://` is assumed.
- **"Log in in browser"** (URL entries) opens the page, then auto-fills the credentials by
  emulating the keyboard: it types the login, presses Tab, types the password and presses
  Enter (or just the password + Enter when there is no login). On Windows this uses
  `SendInput`; on Linux it uses `xdotool`; on macOS it uses `osascript` (System Events).
  Because it types into whatever window is focused, the browser must stay in the foreground
  while it runs, and it works best on simple, single-step login forms.
- **Machine entries** start an RDP session to the given host/port. On Windows this runs
  `mstsc.exe /v:host:port`; if a login is present *and no credential for that host already
  exists*, the app stores one with `cmdkey` so the session authenticates automatically,
  then **deletes that credential automatically** once the RDP window closes (using the
  Windows Credential API). A pre-existing credential you created yourself is never touched.
  On Linux it shells out to `xfreerdp`; on macOS it opens an `rdp://` URL.

## Security notes & limitations

- **Your master password is the only key.** There is no recovery — if you forget it, the
  data is unrecoverable by design. Keep a backup of `vault.pmv` somewhere safe.
- Decrypted data and the master password exist in process memory while the vault is
  unlocked. This is normal for password managers but is not hardened against an attacker
  who already controls your machine (memory scraping, keyloggers, etc.).
- The clipboard is used for copy actions; clipboard contents may be read by other apps.
- Launching RDP with a stored login writes the password to Windows Credential Manager via
  `cmdkey` so `mstsc` can authenticate, but only if no credential for that host already
  exists. The app removes that credential automatically when the RDP window closes, so it
  does not linger. Credentials you stored yourself are left alone. Leave the login blank to
  be prompted by `mstsc` instead.
- New vault saves use Argon2id. Legacy `PBKDF2-SHA256` vault files can still be opened;
  the next save migrates them to the Argon2id file format.
```
