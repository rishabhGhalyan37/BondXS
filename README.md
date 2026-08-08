# BondXS

BondXS is a simple local-network file-transfer website. Run it on the PC that will receive files, then connect from another PC or phone on the same Wi-Fi.

## One-click launch

Double-click **Launch BondXS.cmd**. It starts BondXS and opens `http://localhost:5077`.

## Send files from another device

1. On the receiving PC, keep BondXS open.
2. Scan its QR code with the sending device. It opens the correct address and fills the receiver access code.
3. Confirm the Device ID, click **Connect**, choose files, and upload.

If you cannot scan the QR code, open Command Prompt on the receiver, run `ipconfig`, locate its Wi-Fi or Ethernet **IPv4 Address**, then open `http://<IPv4 Address>:5077` on the sender. Enter the receiver access code shown on the BondXS page.

Received files are stored in `Transfers\Incoming` and are excluded from Git.

## Requirements

Windows with the .NET 8 SDK. Both devices must be on the same local network.
