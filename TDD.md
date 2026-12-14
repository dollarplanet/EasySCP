# Technical Design Document (TDD): Easy SCP

## 1. Ringkasan Aplikasi & Tujuan

**Easy SCP** adalah aplikasi desktop lintas platform berbasis **C# (.NET modern) + Avalonia UI** yang dikembangkan dan dijalankan sepenuhnya menggunakan **Visual Studio Code (VS Code)**. Aplikasi ini dirancang secara universal untuk mengunduh file dari beberapa **Cloud VPS** melalui **SCP** dengan dukungan autentikasi **SSH Key** maupun **Password** yang dapat dikonfigurasi berbeda untuk tiap VPS.

### Karakteristik Utama

* **Universal File Downloader**: Mengunduh file apa saja dari VPS (arsip `.tar.gz`/`.zip`, log, dump, laporan, konfigurasi, artefak build, dsb.).

* **Multi-VPS & Autentikasi Fleksibel**: Mendukung banyak VPS dengan IP/host, port, username, serta metode autentikasi **SSH Key** (dengan/tanpa passphrase) atau **Password** yang berbeda-beda tiap VPS.

* **Multi-Target per VPS**: Setiap VPS dapat memiliki satu atau beberapa aturan unduhan file (*Download Rule / Job*) dengan direktori remote, pola/nama file, dan direktori tujuan lokal yang berbeda.

* **Penjadwalan Otomatis (Saat Aplikasi Terbuka)**: Menjalankan unduhan otomatis berdasarkan jadwal selama jendela/aplikasi Easy SCP sedang terbuka (tanpa background service, Windows Service, atau daemon OS).

* **Unduh Manual**: Pengguna dapat menjalankan unduhan secara manual per rule, per VPS, atau seluruh rule aktif kapan saja.

## 2. Tech Stack & Lingkungan Pengembangan

* **Bahasa & Runtime**: C# di .NET modern (target `.NET 8` atau `.NET 10`).

* **UI Framework**: Avalonia UI (lisensi 100% open-source MIT, mendukung pola MVVM).

* **Editor & Workflow**: Visual Studio Code + ekstensi C# / Avalonia (`dotnet build`, `dotnet run`, `dotnet publish` via terminal VS Code tanpa ketergantungan Visual Studio penuh).

* **Library yang Direkomendasikan**:

  * `SSH.NET` (`Renci.SshNet`) untuk koneksi SSH, autentikasi (`PrivateKeyAuthenticationMethod` dan `PasswordAuthenticationMethod`), serta transfer file (`ScpClient` / `SftpClient` sesuai kebutuhan listing/transfer).

  * `System.Text.Json` untuk menyimpan konfigurasi VPS, daftar rule download, dan riwayat log lokal.

  * `CommunityToolkit.Mvvm` (opsional, ringan) untuk `ObservableObject`, `RelayCommand`, dan binding MVVM bersih.

## 3. Arsitektur & Struktur Folder Proyek

Gunakan pola **MVVM (Model - View - ViewModel)** agar logika transfer SCP/SSH, penjadwalan, dan antarmuka Avalonia terpisah dengan rapi.

```
EasyScp/
├── EasyScp.csproj
├── Program.cs
├── App.axaml
├── App.axaml.cs
├── Models/
│   ├── AuthMethodType.cs
│   ├── VpsProfile.cs
│   ├── DownloadRuleConfig.cs
│   ├── ScheduleConfig.cs
│   ├── TransferLogRecord.cs
│   └── AppSettings.cs
├── Services/
│   ├── IConfigStore.cs
│   ├── JsonConfigStore.cs
│   ├── ISecretProtector.cs
│   ├── IScpTransferService.cs
│   ├── ScpTransferService.cs
│   ├── ISchedulerService.cs
│   ├── AppOpenSchedulerService.cs
│   └── RemoteFileMatcher.cs
├── ViewModels/
│   ├── MainWindowViewModel.cs
│   ├── VpsEditorViewModel.cs
│   ├── DownloadRuleEditorViewModel.cs
│   └── LogViewerViewModel.cs
├── Views/
│   ├── MainWindow.axaml
│   ├── MainWindow.axaml.cs
│   ├── VpsEditorWindow.axaml
│   ├── DownloadRuleEditorWindow.axaml
│   └── LogViewerWindow.axaml
└── Data/
    └── (disimpan di direktori AppData lokal user saat runtime)

```

## 4. Model Data & Skema Konfigurasi

### 4.1 `AuthMethodType` (Enum)

Menentukan metode autentikasi yang digunakan untuk terhubung ke VPS:

* `SshKey`: Autentikasi menggunakan file SSH private key (opsional dengan passphrase).

* `Password`: Autentikasi menggunakan password user SSH.

### 4.2 `VpsProfile`

Merepresentasikan satu server Cloud VPS.

* `Id` (`string` / `Guid`): Identifier unik VPS.

* `Name` (`string`): Nama tampilan VPS (contoh: `VPS-Jakarta-01`, `VPS-SG-App`).

* `Host` (`string`): Alamat IP atau domain VPS.

* `Port` (`int`): Port SSH/SCP (default `22`).

* `Username` (`string`): User SSH pada VPS.

* `AuthMethod` (`AuthMethodType`): Pilihan autentikasi (`SshKey` atau `Password`).

* `Password` (`string?`): Digunakan jika `AuthMethod == AuthMethodType.Password`.

* `PrivateKeyPath` (`string?`): Path file SSH private key khusus VPS ini (contoh: `~/.ssh/vps_jakarta_ed25519`), digunakan jika `AuthMethod == AuthMethodType.SshKey`.

* `KeyPassphrase` (`string?`): Opsional, jika private key dilindungi passphrase.

* `IsEnabled` (`bool`): Mengaktifkan/menonaktifkan seluruh rule pada VPS ini.

### 4.3 `DownloadRuleConfig`

Merepresentasikan satu target file/pola unduhan di dalam sebuah `VpsProfile`.

* `Id` (`string` / `Guid`): Identifier unik rule.

* `VpsId` (`string`): Referensi ke `VpsProfile.Id`.

* `RuleName` (`string`): Label deskriptif rule (contoh: `Nginx Access Log`, `Daily Archive`, `App Config`).

* `RemoteDirectory` (`string`): Direktori sumber file di VPS (contoh: `/var/log/nginx/` atau `/home/deploy/exports/`).

* `FileNamePattern` (`string`): Nama file eksak atau pola nama file di `RemoteDirectory` (contoh: `export_{yyyy-MM-dd}.tar.gz`, `app_*.zip`, atau `report.csv`).

* `LocalDownloadDirectory` (`string`): Path folder tujuan download di komputer lokal (contoh: `D:\EasyScp\VPS-Jakarta-01\nginx-logs\`).

* `OverwriteExisting` (`bool`): Menimpa atau melewati file lokal jika nama file sama sudah ada.

* `IsEnabled` (`bool`): Mengaktifkan/menonaktifkan rule ini.

* `Schedule` (`ScheduleConfig`): Pengaturan jadwal otomatis.

* `LastRunAt` (`DateTimeOffset?`): Waktu terakhir rule dieksekusi.

* `LastStatus` (`string?`): `Success` | `Failed` | `Skipped` | `Running`.

### 4.4 `ScheduleConfig`

Aturan jadwal otomatis yang hanya berjalan saat aplikasi **Easy SCP** terbuka.

* `IsAutoScheduleEnabled` (`bool`): Mengaktifkan jadwal otomatis untuk rule ini.

* `IntervalType` (`string`): `IntervalMinutes` | `DailyAtTime` | `WeeklyAtTime`.

* `IntervalMinutes` (`int?`): Interval dalam menit (misalnya setiap `30` atau `120` menit).

* `DailyTimeOfDay` (`string?`): Jam harian dengan format `HH:mm` (contoh `"01:15"`).

* `DaysOfWeek` (`List<DayOfWeek>`): Daftar hari jika `IntervalType == "WeeklyAtTime"`.

* `CatchUpWhenAppOpens` (`bool`): Jika jadwal sempat terlewat saat aplikasi tertutup, jalankan satu kali segera setelah aplikasi dibuka.

### 4.5 `TransferLogRecord`

Catatan hasil transfer untuk memantau status unduhan dan error.

* `Id` (`string`)

* `Timestamp` (`DateTimeOffset`)

* `VpsName` (`string`)

* `RuleName` (`string`)

* `RemoteFilePath` (`string`)

* `LocalFilePath` (`string`)

* `FileSizeBytes` (`long`)

* `Success` (`bool`)

* `Message` (`string`)

## 5. Spesifikasi Fungsional & Alur Kerja

### 5.1 Manajemen VPS & Multi-Rule per VPS

* Pengguna dapat menambah, mengubah, dan menghapus `VpsProfile`.

* Pada form editor VPS, pengguna dapat memilih metode autentikasi (`SSH Key` atau `Password`), dan tampilan input menyesuaikan pilihan tersebut (input path private key + passphrase untuk `SSH Key`, atau input password masked untuk `Password`).

* Setiap `VpsProfile` memiliki daftar `DownloadRuleConfig` masing-masing.

* Dalam satu VPS, pengguna dapat membuat banyak rule dengan direktori sumber di VPS, pola nama file, dan folder tujuan download lokal yang berbeda-beda.

### 5.2 Resolusi File & Pengunduhan via SCP

1. Validasi konfigurasi dasar (`Host`, `Port`, `Username`, `RemoteDirectory`, `LocalDownloadDirectory`) serta validasi kredensial sesuai `AuthMethod`:

   * Jika `SshKey`: pastikan `PrivateKeyPath` terisi dan file key tersedia.

   * Jika `Password`: pastikan `Password` tidak kosong.

2. Buat folder `LocalDownloadDirectory` secara otomatis jika belum ada (`Directory.CreateDirectory`).

3. Buat `ConnectionInfo` SSH menggunakan `PrivateKeyAuthenticationMethod` atau `PasswordAuthenticationMethod` sesuai pengaturan pada `VpsProfile`.

4. Tentukan nama/path file target di `RemoteDirectory`:

   * Evaluasi placeholder tanggal bila ada (misalnya `{yyyy}`, `{MM}`, `{dd}`, `{yyyy-MM-dd}`).

   * Jika menggunakan wildcard (misalnya `*.tar.gz` atau `build_*.zip`), cocokkan file yang sesuai di direktori target (jika lebih dari satu file cocok, pilih file terbaru berdasarkan waktu modifikasi).

   * Jika nama file sudah spesifik, gunakan langsung path file tersebut.

5. Unduh file lewat SCP ke file sementara (misalnya `<namafile>.part`) lalu pindahkan/rename menjadi nama file final setelah selesai agar file tidak setengah jadi jika transfer gagal.

6. Perbarui `LastRunAt`, `LastStatus`, dan tambahkan `TransferLogRecord`.

### 5.3 Scheduler Saat Aplikasi Terbuka

* Menggunakan timer berbasis `PeriodicTimer` dan `CancellationToken` yang terikat pada masa aktif jendela/aplikasi **Easy SCP**.

* **Tidak membuat** background service, Windows Service, atau scheduled task OS.

* Saat aplikasi ditutup, timer dibatalkan dan seluruh proses berhenti bersih.

* Gunakan `SemaphoreSlim(1, 1)` per `rule.Id` untuk mencegah eksekusi ganda pada rule yang sama.

## 6. Desain UI (Avalonia UI)

Tata letak antarmuka **Easy SCP** dibuat jelas, ringan, dan ringkas:

* **Sidebar Kiri**: Daftar **VPS Profiles** (menampilkan nama VPS, IP, jenis auth `Key`/`Password`, status aktif, dan tombol `+ Tambah VPS`).

* **Area Utama**:

  * Ringkasan VPS terpilih + tombol **Test Koneksi** dan **Download Semua Rule VPS**.

  * Daftar **Download Rules** pada VPS terpilih (menampilkan nama rule, remote directory, file pattern, local download path, jadwal, status terakhir, tombol **Download**, **Edit**, **Hapus**, serta switch aktif).

* **Panel Bawah**: Log transfer real-time (waktu, VPS, rule, file tujuan, ukuran, status, dan detail pesan error).

## 7. Keamanan, Error Handling & Batasan

* **Isolasi & Keamanan Kredensial**:

  * Setiap `VpsProfile` menyimpan pengaturan autentikasinya sendiri (`SSH Key` atau `Password`).

  * Gunakan `ISecretProtector` untuk mengenkripsi kredensial sensitif (`Password` dan `KeyPassphrase`) saat disimpan ke file konfigurasi lokal (misalnya menggunakan DPAPI pada Windows dan enkripsi berbasis kunci lokal/keyring pada Linux/macOS), serta jangan pernah mencetak password/passphrase ke dalam log.

* **Stabilitas & Memori**: Gunakan *streaming* / buffer berukuran wajar (misalnya `81920` bytes) saat menyalin data agar ukuran file besar tidak membebani memori.

* **Optimasi Build**: Mendukung konfigurasi trimming/publish ringan di `.NET` modern agar konsumsi RAM dan ukuran distribusi aplikasi tetap efisien.

* **Penanganan Error**: Kegagalan koneksi SSH, autentikasi (key maupun password), file tidak ditemukan, atau izin folder lokal harus dicatat ke log tanpa menghentikan aplikasi atau mengganggu rule/VPS lainnya.

* **Thread Safety**: Seluruh proses SCP/jaringan berjalan secara asinkron (`async/await`) dan memperbarui state UI/log secara aman.

## 8. Kriteria Penerimaan (Acceptance Criteria)

1. Aplikasi **Easy SCP** dapat di-build dan dijalankan dari VS Code melalui `dotnet build` dan `dotnet run`.

2. Pengguna dapat mengelola beberapa VPS dengan IP berbeda serta memilih autentikasi **SSH Key** maupun **Password** pada masing-masing VPS.

3. Pada satu VPS, pengguna dapat membuat beberapa rule download dengan direktori remote, pola/nama file, dan direktori download lokal berbeda.

4. Pengunduhan manual via SCP berhasil menyimpan file ke path lokal tujuan yang dikonfigurasi.

5. Jadwal otomatis berjalan hanya saat aplikasi Easy SCP terbuka, dan berhenti saat aplikasi ditutup tanpa mendaftarkan background service.

6. Error koneksi, autentikasi gagal, atau file tidak ada tercatat dengan jelas di panel log tanpa membocorkan password dan tanpa membuat aplikasi crash.