GDG FOLDER SHARE

Only files placed directly inside the "share" folder are shown to students and available for download. Files elsewhere in the project folder are not shared.

Start sharing
1. Copy the files you want students to download into the share folder.
2. Double-click GDG-Folder-Share-TCP.exe and choose the network interface students will use from the numbered list of active IPv4 interfaces.
3. If Windows Firewall asks, allow access on Private networks.
4. Give students the address shown in the console window. They must be on the same Wi-Fi/LAN as the selected interface.
5. Keep the program running while they download. Press Ctrl+C (or close the window) to stop sharing.

The app shares files read-only and does not upload anything to the internet. Large files support HTTP range requests for resuming interrupted downloads.

Network notes
- The host computer needs a stable LAN address while students download.
- Guest Wi-Fi, client isolation, school firewall rules, or VPN settings may block devices from reaching each other. Ask the network administrator to allow inbound TCP port 8080 from the student network if needed.
- The executable is built for Windows 64-bit.
