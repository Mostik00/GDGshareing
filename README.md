# GDGshareing

A small Windows app for sharing files with students on the same local network.

## What it does

- Shows a download page for files placed directly in `share/`.
- Serves files read-only over HTTP on port `8080`.
- Supports byte-range requests so large downloads can resume when the browser supports it.
- Does not upload files to the internet.

## Build

Requires the .NET 10 SDK and Windows x64. From the project directory, run:

```powershell
dotnet publish -c Release -o publish
```

The self-contained executable is created at `publish/GDG-Folder-Share.exe`.

## Run

1. Place `GDG-Folder-Share.exe` beside the `share` folder.
2. Put files for students directly inside `share/`.
3. Run the executable and select the network interface students will use. The app shows each active interface and its IPv4 address.
4. If Windows Firewall prompts, allow access on the appropriate private network.
5. Give students the address printed by the app. Their devices must be on the same Wi-Fi or LAN as the selected interface.
6. Keep the app running while downloads are in progress.

Only files directly inside `share/` are listed and downloadable. Other project files are not served. The app listens on TCP port `8080`; Wi-Fi client isolation or network firewall rules can prevent students from connecting.

## Repository contents

Large student content, generated executables, and build output are intentionally excluded from Git. Distribute student files separately in the `share/` folder.
