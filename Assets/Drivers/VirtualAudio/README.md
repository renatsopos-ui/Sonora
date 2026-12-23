# Virtual audio drivers

## VB-CABLE from VB-Audio

VB-CABLE is donationware. All contributions are welcome at [www.vb-cable.com](https://www.vb-cable.com/). The original [Pack 46 ZIP](https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip) is provided intact. See the enclosed readme.txt and [VB-Audio's licensing and distribution terms](https://vb-audio.com/Services/licensing.htm). Check professional licensing before deployment. The driver is separately licensed and is excluded from Sonora's MIT license.

SHA-256 `BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90`

Sonora only opens the vendor's standalone x64 installer at the user's request. It verifies the archive hash and Windows signatures on the setup, x64 driver and catalog before requesting elevation. Run `dotnet run --project Tests -c Release -- --driver-check` to validate and extract the package without executing it. If you omit the ZIP, the UI links to [the official download](https://vb-audio.com/Cable/).

Select Install Driver in the vendor setup. Use that same setup for removal. Restart Windows after either operation. The application does not reboot the computer. Choose CABLE Input in Sonora and CABLE Output in the receiving program.

## Optional custom Virtual Mic Bridge

A distributor who owns a signed x64 audio bridge can place a self-contained, Authenticode-signed **VirtualMicBridge.msi** here before building. Use a package that creates a paired render and capture endpoint named **Virtual Mic Bridge** and includes a Windows-signed driver package. Check the publisher and distribution rights before building. Do not include an unrelated product under this name.

The build embeds the MSI SHA-256 in Core.Hardware. A clean rebuild is required when the package changes. VirtualDriverManager checks the hash and Windows trust policy before invoking the system Windows Installer through UAC. Installation, repair and removal use /i, /fa and /x with /quiet /norestart. A missing or replaced package produces an error before elevation. The application never changes driver signing policy.

The MSI must provide transactional install/rollback, repair, and removal for its own devices. In particular, a failed install must restore a previous working version. Keep the original installer available for maintenance. A build with a pinned custom MSI uses it instead of the VB-CABLE package. A successful MSI exit followed by no render endpoint for 15 seconds is reported separately. Restart-required exit codes are reported to the user. There is no forced reboot.

Test sign-in as a standard user, UAC cancellation, invalid signatures, failure rollback, first install, repair, removal, and rediscovery on a disposable Windows machine before distributing any driver-enabled build.
