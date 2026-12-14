<p align="center">
  <img src="packaging/appimage/easyscp.svg" alt="Easy SCP icon" width="96" height="96" />
</p>

<h1 align="center">Easy SCP</h1>

<p align="center">✨ <em>Download files from many Cloud VPS servers over SSH/SCP with automatic schedules while the app is open.</em> ✨</p>

Easy SCP is a cross-platform desktop application built with **C# (.NET 10)** and **Avalonia UI** for downloading files from multiple Cloud VPS servers over SSH/SFTP. It supports per-VPS SSH key or password authentication, multiple download rules per server, automatic schedules while the application is open, and encrypted local storage of credentials.

## ⚡ Features

- 🌐 **Multi-VPS management** — Add, edit, delete, enable, or disable any number of VPS profiles. Each profile stores its own host/IP, SSH port, username, and authentication method.
- 🔑 **Flexible authentication** — Per-VPS **SSH Key** (optionally protected by a passphrase) or **Password** authentication.
- 🗂️ **Multiple download rules per VPS** — Each rule has its own remote directory, file name/pattern, local destination folder, overwrite behavior, and schedule.
- 🎯 **Glob & date placeholders** — Match files with `*` and `?` wildcards and expand date placeholders such as `{yyyy}`, `{MM}`, `{dd}`, or `{yyyy-MM-dd}` using .NET date formats.
- ⏰ **Automatic scheduling while app is open** — Supports interval (every N minutes), daily at a specific time, and weekly on selected days. Optional catch-up runs a missed schedule once after the app opens again.
- 📥 **Manual downloads** — Run a single rule or all enabled rules for a selected VPS at any time.
- 🔌 **Connection testing** — Verify host reachability and credentials before running rules.
- 📊 **Real-time progress & cancellation** — Track file size, percentage, transfer speed, and status; cancel individual transfers from the Progress tab.
- 📜 **Transfer log & history** — View real-time activity and search/browse the complete log history. Passwords and passphrases are never logged.
- ⚛️ **Atomic downloads** — Files are written to a temporary `.part` file and renamed to the final name only after a successful transfer.
- 🌍 **Localization** — Interface available in English, Indonesian, 中文, Українська, ไทย, Tiếng Việt, and 日本語.
- 🎨 **Themes** — System, Light, Dark, and Hacker themes.
- 🔒 **Secure credential storage** — Passwords and key passphrases are encrypted with AES-GCM using a locally generated 256-bit key.

## 🧰 Tech Stack

- **Language / Runtime:** C# / .NET 10 (`net10.0`)
- **UI Framework:** Avalonia UI 12 with Fluent2 theme and Inter font
- **MVVM:** CommunityToolkit.Mvvm
- **SSH / File Transfer:** SSH.NET (`Renci.SshNet`) using `SftpClient`
- **Configuration & Logs:** `System.Text.Json`
- **Tests:** xUnit

## ✅ Requirements

### 🖥️ End users (packaged builds)

- **Windows 10/11** or a **Linux desktop** with standard desktop libraries (X11/Wayland and fontconfig).
- **No .NET runtime or SDK is required** — release packages are self-contained.
- **No OpenSSH, `ssh`, or `scp` installation is required** — SSH/SFTP support is built into the application.
- On the **VPS side**:
  - An SSH server must be running.
  - The SFTP subsystem must be enabled (standard on OpenSSH).
  - The SSH port must be reachable (default `22`).
  - Valid credentials (password or private key) must be provided.

### 🛠️ Building from source

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Git
- On Linux, the standard Avalonia desktop dependencies (X11/Wayland and fontconfig libraries).

## 📦 Installation

### 🚀 Prebuilt packages

Build artifacts are placed in the `artifacts/` directory by the publish scripts:

- **Windows:** `artifacts/EasySCP-win-x64.exe` — a single self-contained executable.
- **Linux:** `artifacts/EasySCP-x86_64.AppImage` — a self-contained AppImage. Make it executable and run it:

```bash
chmod +x EasySCP-x86_64.AppImage
./EasySCP-x86_64.AppImage
```

### 🔨 Build and run from source

```bash
# Restore dependencies and build
dotnet build

# Run the application
dotnet run
```

For a Release build:

```bash
dotnet build --configuration Release
dotnet run --configuration Release
```

## 📦 Packaging

The repository includes cross-platform publish scripts that produce self-contained artifacts.

### 🪟 Windows single-file executable

```bash
./scripts/publish-windows.sh
```

Output: `artifacts/EasySCP-win-x64.exe`

The script publishes for `win-x64` with `PublishSingleFile=true`, native libraries included for self-extract, compression enabled, and no PDB files, then verifies that the publish output is exactly one executable.

### 🐧 Linux AppImage

```bash
./scripts/publish-appimage.sh
```

Output: `artifacts/EasySCP-x86_64.AppImage`

The script:

1. Publishes the app for `linux-x64` as self-contained.
2. Assembles an `AppDir` using the desktop entry, icon, and `AppRun` from `packaging/appimage/`.
3. Resolves `appimagetool` from `APPIMAGETOOL`, `PATH`, or downloads a checksum-verified copy into `.tools/`.
4. Builds the AppImage.

Optional environment variables:

```bash
VERSION=1.2.3 ./scripts/publish-appimage.sh
APPIMAGETOOL=/path/to/appimagetool ./scripts/publish-appimage.sh
```

### 🚀 Automated releases

Pushing a tag matching `v{number}.{number}.{number}` (for example `v1.2.3`) triggers the **Release** GitHub Actions workflow, which builds the Windows executable and Linux AppImage and attaches both to a new GitHub Release:

```bash
git tag v1.2.3
git push origin v1.2.3
```

Tags that do not match this pattern are ignored.

## 🖥️ Usage

1. **Add a VPS profile** — Click **+ Add VPS** in the sidebar. Fill in the name, host/IP, SSH port, username, and authentication method:
   - **SSH Key:** provide the private key path (supports `~` expansion) and an optional passphrase.
   - **Password:** provide the SSH user password.
2. **Test the connection** — Select the VPS and click **Test Connection** to verify access.
3. **Create a download rule** — Click **+ Add Rule**. Configure:
   - **Rule Name** — descriptive label, e.g. `Nginx Access Log`.
   - **Remote Directory** — source directory on the VPS, e.g. `/var/log/nginx/`.
   - **File Name / Pattern** — exact file name or glob pattern, e.g. `access_*.log` or `export_{yyyy-MM-dd}.tar.gz`.
   - **Local Download Folder** — destination folder on this computer; created automatically if missing.
   - **Overwrite local file if it already exists** — enable to replace existing files, otherwise existing files are skipped.
   - **Enable rule** — controls whether the rule can run.
   - **Automatic schedule** — optional interval, daily, or weekly schedule with optional catch-up.
4. **Run downloads**:
   - Click **Download** on a rule to run it immediately.
   - Click **Download All Rules** to run every enabled rule on the selected VPS.
   - Scheduled rules run automatically only while Easy SCP is open.
5. **Monitor transfers**:
   - The **Transfer Log** tab shows real-time activity (newest first).
   - The **Progress** tab shows per-file progress, speed, size, status, and a cancel button.
   - Use **View All Logs** to browse and search the full transfer history.

## 🗂️ File Patterns & Date Placeholders

Patterns are matched against the file name only (not the full path) and are case-sensitive.

| Pattern | Meaning | Example |
| --- | --- | --- |
| `*` | Zero or more characters | `access_*.log` matches `access_2026-12-14.log` |
| `?` | Exactly one character | `app_?.zip` matches `app_1.zip`, not `app_10.zip` |
| No wildcard | Exact file name | `report.csv` matches only `report.csv` |
| `{format}` | .NET date format using local time and invariant culture | `{yyyy}`, `{MM}`, `{dd}`, `{yyyy-MM-dd}`, `{yyyyMMdd_HHmmss}` |

Notes:

- All matching files are downloaded, sorted from newest to oldest by modification time.
- Files are saved with their original names in the local download folder.
- Placeholders with an invalid format are left as-is.

Examples:

- `export_{yyyy-MM-dd}.tar.gz` → `export_2026-12-14.tar.gz`
- `backup_{yyyyMMdd}.zip` → `backup_20261214.zip`
- `logs_*.tar.gz` → all matching archives, newest first

## ⏰ Scheduling

Scheduling runs only while the Easy SCP window/app is open. No background service, Windows Service, scheduled task, or daemon is registered.

Supported schedule types:

- **Every N minutes** — runs when at least N minutes have elapsed since the last run.
- **Daily at a specific time** — runs once per day at `HH:mm`.
- **Weekly on specific days & time** — runs on selected days at `HH:mm`.

**Catch-up:** If a daily or weekly schedule was missed while the app was closed and catch-up is enabled, the rule runs once shortly after the app opens. If catch-up is disabled, missed schedules are skipped until the next occurrence.

Concurrency is guarded per rule so the same rule cannot run twice simultaneously.

## 🔐 Data Storage & Security

Configuration and logs are stored locally in the user's application data directory:

- **Windows:** `%LOCALAPPDATA%\EasySCP\`
- **Linux:** typically `~/.local/share/EasySCP/`

Files:

| File | Purpose |
| --- | --- |
| `config.json` | App settings, VPS profiles, download rules, window placement, language, theme |
| `logs.json` | Transfer log history |
| `secret.key` | Random 256-bit master key for encrypting credentials |

Security details:

- SSH passwords and key passphrases are encrypted with **AES-GCM** before being written to `config.json`.
- The master key is stored locally in `secret.key`. On Unix-like systems, both the data directory and key/config files are restricted to the current user (best effort, mode `600`/`700`).
- Passwords and passphrases are never written to logs or displayed in transfer error messages.
- Configuration and log writes are atomic (temporary `.tmp` file then move) to avoid partial/corrupt files.
- Corrupt configuration or log files are archived with a `.bad-<timestamp>` suffix instead of crashing the app.
- If a credential cannot be decrypted (for example after moving `config.json` to another device or deleting `secret.key`), re-enter that credential in the VPS editor.
- On Linux, credentials use the local key file rather than a system keyring; protect your user account and the EasySCP data directory accordingly.

## 🧱 Project Structure

```text
EasySCP/
├── App.axaml / App.axaml.cs       # Application startup and composition
├── Program.cs                     # Entry point and Avalonia bootstrap
├── EasySCP.csproj                 # App project configuration
├── Models/                        # Data models
│   ├── AppSettings.cs
│   ├── AuthMethodType.cs
│   ├── DownloadRuleConfig.cs
│   ├── ScheduleConfig.cs
│   ├── TransferLogRecord.cs
│   ├── TransferStatus.cs
│   ├── VpsProfile.cs
│   └── WindowPlacement.cs
├── Services/                      # Business logic and infrastructure
│   ├── AppOpenSchedulerService.cs # Timer-based scheduler while app is open
│   ├── DownloadCoordinator.cs     # Orchestrates rule execution, progress, cancellation
│   ├── JsonConfigStore.cs         # Atomic JSON config/log persistence
│   ├── LocalKeySecretProtector.cs # AES-GCM local credential encryption
│   ├── PathHelper.cs              # ~ and environment variable expansion
│   ├── RemoteFileMatcher.cs       # Glob matching and date placeholders
│   ├── ScheduleCalculator.cs      # Schedule due-time calculation
│   ├── ScpTransferService.cs      # SSH/SFTP connection, listing, download
│   ├── SecretRedactor.cs          # Strips secrets from messages
│   ├── ThemeService.cs            # Theme handling
│   └── WindowPlacementService.cs  # Window bounds persistence
├── ViewModels/                    # MVVM view models
├── Views/                         # Avalonia windows and dialogs
├── Localization/                  # Embedded JSON language catalogs
├── packaging/
│   ├── appimage/                  # AppImage desktop entry, icon, AppRun
│   └── windows/                   # Windows icon
├── scripts/
│   ├── publish-windows.sh
│   └── publish-appimage.sh
├── tests/
│   └── EasySCP.Tests/             # xUnit test project
├── TDD.md                         # Technical design document
└── README.md
```

## 🏗️ Architecture

Easy SCP follows the **MVVM** pattern:

- **Models** hold VPS profiles, download rules, schedules, settings, transfer statuses, and log records.
- **Services** contain SSH/SFTP transfers, configuration persistence, credential encryption, scheduling, file matching, theming, and window placement.
- **ViewModels** coordinate UI state and commands.
- **Views** are Avalonia XAML windows and dialogs.

When a rule runs, Easy SCP:

1. Validates the VPS and rule configuration.
2. Connects via SFTP using SSH.NET with the configured authentication method.
3. Expands date placeholders and resolves matching remote files (newest first for wildcard patterns).
4. Creates the local destination directory if needed.
5. Streams each file to a temporary `.part` file using an 81,920-byte copy buffer, reporting progress periodically.
6. Renames the `.part` file to its final name after a successful transfer, or removes it on failure/cancellation.
7. Updates `LastRunAt`, `LastStatus`, and appends a transfer log record.

The scheduler uses an asynchronous timer bound to the application's lifetime; it stops cleanly when the app closes.

## 🧪 Running Tests

```bash
dotnet test
```

The xUnit test project covers configuration storage, credential protection, scheduling logic, file matching, download coordination, transfer progress items, localization, themes, and window placement.

## 🛠️ Troubleshooting

| Problem | What to check |
| --- | --- |
| Connection test fails | Verify host/IP, port (default `22`), username, and that the SSH server is reachable. |
| Authentication rejected | For SSH Key, confirm the private key path exists and the passphrase (if any) is correct; check that the key is in a supported format. For Password, verify the password. |
| "No files match the pattern" | Ensure the remote directory exists and the pattern matches file names only (case-sensitive). Check date placeholder output. |
| Local folder error | Ensure Easy SCP has permission to create/write the destination folder. |
| Credential decrypt warning after moving data | `config.json` and `secret.key` must stay together. Re-enter affected credentials if the key is lost. |
| Missed schedule did not run | The app only runs schedules while open. Enable catch-up or keep the app open at the scheduled time. |
| Leftover `.part` files | A transfer was interrupted or failed. They can be safely deleted manually. |

## 📝 Notes

- `.part` temporary files are removed on failure or cancellation in normal operation; leftovers from a hard crash can be deleted manually.
- Rule statuses are persisted, but a transient `Running` status is cleared on load so an interrupted session never locks a rule.
- The technical design document is available in [`TDD.md`](TDD.md) (in Indonesian).
