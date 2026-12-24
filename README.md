# WinToTV

Show your Windows 11 PC on a TV over your home network, with sound.

![WinToTV showing a PC screen on a TV](assets/screenshot.png)

> **Test version.** The stream has been checked with a simulated TV, but playback on a real TV has not been confirmed yet.

WinToTV is for TVs that Windows 11 can't find in its own **Cast** panel (Win+K, "No displays are available"). It doesn't need Miracast. It sends your screen through your normal home network to the media player built into the TV.

## Get started

1. Download `WinToTV.exe` from [Releases](../../releases). There is nothing to install.
2. Turn on the TV and connect it to the same network as your PC. Wi-Fi and cable both work.
3. Open WinToTV, choose your TV and select **Show my screen**.
4. If Windows Firewall or the TV asks for permission, choose **Allow**.

The app isn't code-signed, so Windows SmartScreen may warn you the first time you open it.

## What it does

- Sends one screen, with or without the PC's sound, in Full HD at 30 or 60 fps, or in HD for weak Wi-Fi.
- Shows a live preview of the screen the TV will get.
- Remembers your TV by its MAC address and device ID, so it is found again after the router gives it a new IP address.
- Keeps the PC awake while showing, and stops when you close the app or leave the picture on the TV.

## Good to know

- **There is a delay of a few seconds**, because the TV buffers video. Films, photos and slides are fine. Games and using the mouse while watching the TV are not.
- It mirrors a screen. It can't add the TV as an extra display.
- Copy-protected video, such as some streaming services, appears black.
- The PC keeps playing its own sound too. Mute your speakers rather than the PC.
- The stream isn't encrypted. It is served only to the chosen TV's IP address, at a random link, and only while showing.
- If your TV does appear in the Cast panel, use that instead. It has far less delay, and WinToTV has a shortcut to it.

## Which TVs work

The TV must be a DLNA media renderer that plays H.264 video. Many smart TVs are. WinToTV finds a Samsung RU7472 (2019) correctly; playback on it is still to be confirmed.

## If it doesn't work

| Problem | Try this |
| --- | --- |
| No TV found | Check that the TV is on and not on a guest network, then select **Search again**. |
| The TV didn't open the picture | Allow WinToTV in Windows Firewall for private networks. On Samsung TVs, also check the TV's device connection settings. |
| The picture stutters | Choose **HD, for weak Wi-Fi**, or connect the PC or the TV by cable. |

## Build it yourself

Windows 11 already includes the compiler. No SDK is needed.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1   # creates dist\WinToTV.exe
powershell -ExecutionPolicy Bypass -File test.ps1    # runs the tests
```

Screen capture uses GDI, sound uses WASAPI loopback, and encoding uses Windows Media Foundation. WinToTV repackages the result as an MPEG transport stream, serves it over HTTP and starts it on the TV through UPnP AVTransport.
