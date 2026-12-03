# You're on Mute: project brief

A small Windows tray app. One hotkey mutes or unmutes your microphone in every app (Teams, Zoom, Meet, Discord and others), and a small dot on screen always shows whether you're muted or live. Fully offline. Published to the Microsoft Store as an MSIX under the developer name 10xT.

**Name:** You're on Mute (Store title: "You're on Mute: Mic Mute Hotkey and Live Light"). Run a Store and UK IPO trademark check before reserving it in Partner Center.

- Display name (with the apostrophe): `You're on Mute`. Code and package identifiers can't contain an apostrophe, so use `YoureOnMute` for the solution, project, namespace and package identity name.
- Store listing hook: "Never hear 'you're on mute' again."
- Backup name: OnMute.

## Who it's for
Office and remote workers who live in video calls and have been caught talking while muted, or worse, talking while they thought they were muted.

## Market and edge
- PowerToys removed its Video Conference Mute tool in v0.88 (2025). Windows 11's Win+Alt+K only works in Teams and a few apps that support it. Several small Store apps already offer a mute hotkey.
- Our edge:
  1. A status dot you trust: always accurate, even when you mute from inside Teams, unplug a headset, or Windows changes the default mic
  2. Smart visibility: the dot appears only while an app is actually using the mic
  3. Invisible to screen shares: the dot never shows up in shared screens or recordings
  4. One click: clicking the pinned taskbar icon toggles mute
  5. Private by design: never records or listens to audio, makes no network calls, collects no telemetry

## Decisions
- Dot defaults: top-right corner, Medium size (64 DIPs; sizes Small 48 / Medium 64 / Large 84 — raised from about 20 px on 2026-12-03 because smaller looked too small on a 1440p screen), with a bold "Muted" / "Live" label under the dot. Fully solid for 1 s after every state change, then fades over 0.5 s to the idle opacity: 60% by default (choices 75% / 60% / 45%), visible only while a mic is in use
- Push-to-talk ships in v1.0.1, not v1.0
- Price: free for v1.0 (revisit once there are reviews)
- Scope (decided 2026-12-03): v1.0 ships the **full** v1.0 list below, welcome screens and hotkey picker included, before the first Store submission
- Mics default to **All mics**. Mixed state: the dot and tray only say Muted when **every** active mic is muted; if any is live, they show Live, and the hotkey then mutes all of them
- Settings window and welcome screens use WPF's built-in **Fluent** theme (.NET 10 `ThemeMode`: System / Light / Dark). The dot and pill keep their fixed brand colours in every theme
- Welcome "pin to taskbar" step: call `TaskbarManager.RequestPinCurrentAppAsync` when `IsPinningAllowed`; otherwise show a one-line tip with a small picture (Start › right-click › Pin to taskbar)
- Hotkey picker accepts any combination with Win, Ctrl, Alt or Shift (warn about Ctrl+Alt because of AltGr), plus standalone F13–F24, Pause and Scroll Lock (for Stream Deck and macro pads)
- Tray right-click menu: Mute/Unmute, Settings, Quit only. Dot size and opacity live in Settings
- Trademark check: done, the name is clear (2026-12-03). The Partner Center account exists; the name is **not reserved yet**

## Behaviour rules (agreed spec)
1. **OS-level mute only.** We mute the Windows capture endpoints and don't try to sync with Teams, Zoom and other apps' own mute buttons. Those apps may still show their mic as "on" while nobody can hear you. Explain this on welcome screen 1 in one line: "Zoom or Teams may still show your mic as on. If You're on Mute says muted, nobody can hear you."
2. **Quitting while muted:** choosing Quit unmutes all mics we muted, then shows a final "You're live" pill. If the app crashed or was killed, it reads the real OS mute state on the next launch and shows it straight away (dot, tray, and a pill if muted). The app never silently leaves a mic muted after a normal quit.
3. **New mics:** with "All mics" on, a newly connected mic takes the current state (muted stays muted).
4. **Lock screen:** on session lock (Win+L, `SessionSwitch` with `SessionLock`), mute all mics. On unlock it stays muted until the user unmutes, and shows a "You're on mute" pill on unlock. There's a setting to turn this off (default on).
5. **Dot shows:** both states by default; setting: Both / Muted only / Live only (plus the existing visibility setting: only when a mic is in use / always / never).
6. **Call start:** when any app starts using a mic (the mic-in-use flag goes from off to on), show the pill for the current state ("You're live" or "You're on mute").
7. **Pill position:** next to the dot (on the side with more room). If the dot is hidden, use the dot's saved position anyway.
8. **Multi-monitor:** the dot stays where the user put it. If that monitor disappears, move it to the same corner of the primary monitor.
9. **Sound order:** on unmute, play the "live" blip first, then unmute about 150 ms later, so the blip doesn't go out through the mic into the call. On mute, mute first, then play the blip.
10. **Screen readers:** announce every state change ("Muted", "Live") via a UI Automation notification event (`AutomationPeer.RaiseNotificationEvent`). Tray tooltip text also reflects the state.

## Store practicalities
- Privacy policy and support page: hosted on GitHub Pages under the 10xT account, one page per app (shared with Pigpen), for example `https://<github-user>.github.io/10xt/youre-on-mute/privacy`. Create it before submission, because Partner Center needs the URL. Status (2026-12-03): no 10xT GitHub Pages site and no support email exist yet; the Store kit's `website/youre-on-mute/privacy.html` and `support.html` are the starting point.
- Test hardware available: a second USB or webcam mic and two monitors. No Bluetooth headset and no second PC or VM, so Bluetooth stays a known gap in the release notes, and the clean install and WACK checks run on the dev PC.
- Support contact: a dedicated email address for 10xT apps (not a personal inbox), listed on the support page and in Partner Center.
- Crash visibility without telemetry: use the Partner Center Health reports (crashes and hangs), which need no code in the app.

## Scope

### v1.0 (submit first)
- Global hotkey, default **Win+Shift+Z** (changed from Win+Shift+A on 2026-12-03: the old PowerToys shortcut was already registered by another app on the developer's PC, so it's likely taken for users too. Win+Shift+Z is easy one-handed and doesn't clash with Win+Shift+Q, which another 10xT app uses). Customisable with a picker. If the hotkey is taken, say so and open the picker. Never default to a Ctrl+Alt combination (AltGr on European keyboards).
- Mute applies to all active capture devices by default (setting: "All mics" / "Default mic only")
- Status dot: small round overlay, always on top, rose = muted, sky blue = live
  - Visibility setting: Only when a mic is in use (default) / Always / Never
  - Draggable; position remembered; snaps to screen edges; 3 sizes
  - Click-through by default; hold Ctrl to drag it
  - Excluded from screen capture by default (`SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE)`), with a setting to show it in shares
- Tray icon reflects state (muted and live variants); left-click toggles mute, right-click opens the menu (Mute/Unmute, Settings, Quit)
- Clicking the pinned taskbar icon toggles mute (single-instance activation: a named Mutex, and a second launch signals the running instance to toggle)
- Pill on every toggle: "You're on mute" / "You're live", which fades in, holds about 1s, then fades out. Click-through, never steals focus.
- Sound: a soft two-tone blip (down for mute, up for unmute). On by default, because confirmation matters mid-call; it plays only to the user's speakers or headphones. Can be switched off.
- 2-screen skippable welcome: (1) what it does plus the hotkey, with a try-it button; (2) dot visibility, sound on/off, pin to taskbar, start with Windows (default on)
- Settings: hotkey, which mics, dot visibility, size and position reset, show in screen shares, sound, theme (System / Light / Dark), start with Windows
- English only; strings in `.resx`

### v1.0.1
- Push-to-talk: hold a key to unmute temporarily; it goes back to muted when you let go
- Separate mute-only and unmute-only hotkeys (for Stream Deck and macro keyboards)

### v1.1 (experimental)
- "You're talking while muted" warning, using the endpoint peak meter (`IAudioMeterInformation`). This needs testing to see whether the meter still reports levels while the endpoint is muted. It must never record or store audio.

**Out of scope:** camera mute (needs a virtual camera driver, which is too heavy for the Store), per-app muting, telemetry

## Tech stack
- .NET 10 (LTS), WPF, C#; target `net10.0-windows10.0.19041.0`
- Audio: NAudio's `NAudio.CoreAudioApi` namespace (NuGet package `NAudio.Wasapi`)
  - `MMDeviceEnumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)`, then `device.AudioEndpointVolume.Mute = true/false`
  - Subscribe to `AudioEndpointVolume.OnVolumeNotification` on every active capture device, so mute changes made elsewhere (in Teams, the Windows sound settings, a headset button) update the dot instantly
  - Implement `IMMNotificationClient` (device added or removed, default device changed) and re-subscribe. Apply the current mute state to newly connected mics when "All mics" is on.
- Mic-in-use detection (for smart dot visibility): poll every second (or watch with `RegNotifyChangeKeyValue`) under `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone` (both the packaged app keys and `NonPackaged\*`). A subkey with `LastUsedTimeStop == 0` and `LastUsedTimeStart > 0` means that app is using the mic right now. Exclude our own app. If the key can't be read, fall back to "Always".
- Global hotkey: `RegisterHotKey` / `UnregisterHotKey` via P/Invoke on a hidden window's HWND. Push-to-talk (v1.0.1) needs key-up detection: use a low-level keyboard hook only for that one configured key, documented in the privacy policy, or poll `GetAsyncKeyState` while the hotkey is held. Never log keystrokes.
- Dot window: borderless WPF window with `Topmost`, `ShowInTaskbar=false`, and extended styles `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT` (click-through; drop TRANSPARENT while Ctrl is held). PerMonitorV2 DPI. Keep its position inside the visible screen area when monitors change.
- Tray: H.NotifyIcon.Wpf with two icons (muted and live)
- Storage: settings JSON in `ApplicationData.Current.LocalFolder`. There's no history and no data to protect.
- Start with Windows: MSIX `windows.startupTask`
- Capabilities: `runFullTrust` only. Changing endpoint mute doesn't capture audio, so no `microphone` capability is needed. Confirm this during testing.

## Brand
- Not pig-themed: this app has its own identity, published under the 10xT developer name.
- Palette (final, "pastel rose and sky"):
  - Rose `#FF7B7B`: muted (app icon, pill accent)
  - Sky `#7AAEFF`: live (live icon, pill accent)
  - Deeper shades for the tray icon and the on-screen dot, which must read at 16-20 px: muted `#EE5E5E`, live `#4F8FF7`
  - Plate `#F3F4F8`: icon background (a cool off-white, so the icon keeps an edge on white Store tiles)
  - Ink `#1C1B29`: text and dark surfaces (pill background)
  - Rose and sky stay distinct for red-green colour-blind users. Muted also always carries a slash, and the switch position differs, so state never relies on colour alone.
- App icon (final, concept E "mic switch"): a pill-shaped switch flicked off, with a slashed mic in a white knob, on a rounded off-white square. A live version (sky switch flicked on, plain mic) is used for Store screenshots and the listing.
- Icon files are in `YoureOnMute-icons.zip`:
  - `Images/`: every MSIX asset (Square150x150Logo, Wide310x150Logo, LargeTile, SmallTile, SplashScreen and StoreLogo at scales 100–400, plus Square44x44Logo at scales and target sizes 16–256). Copy it into `src/YoureOnMute.Package/Images/`.
  - The small taskbar and Start-list sizes (`*_altform-unplated`, `*_altform-lightunplated`) use the round muted icon, because the wide switch is too small to read there.
  - `Tray-Muted.ico` and `Tray-Live.ico` (in `art/`): swap between these on the tray icon as the state changes
  - `YoureOnMute.ico`: the exe's `ApplicationIcon`
  - SVG sources, plus `YoureOnMute-1024.png` and `YoureOnMute-Live-1024.png` for the Store listing
- On-screen dot: a filled circle in the deeper muted or live shade, with the same white glyph as the tray icon (slashed mic for muted, plain mic for live)
- The status colours must be readable by colour-blind users: tell muted and live apart by shape as well as colour (muted = dot with a diagonal slash or a mic-off glyph; live = solid dot or a mic glyph).

## Privacy
- Never records, stores, listens to or transmits audio
- Reads only mute state, device lists and the Windows "mic in use" flags
- No network calls, no telemetry
- Privacy policy: "This app controls your microphone's mute switch locally on your device. It never records or listens to audio, and collects, stores and transmits nothing."

## Store listing wording
"Never hear 'you're on mute' again. Mute your mic in every app with one key, and always see if you're live." Don't name Teams, Zoom or other products in the title (they can go in the description as "works with"). Don't claim camera control.

## Test checklist (the developer has Zoom; the others are free to try)
Must pass:
- Zoom desktop: hotkey mutes and unmutes; Zoom's own meter goes flat when muted; the dot and pill are right; the dot is invisible in a Zoom screen share; the "You're live" pill appears when joining a meeting
- Windows Settings › Sound › Input › Test your microphone: the meter goes flat when muted (a quick check with no call needed)
- Google Meet in Edge or Chrome: free with any Google account; tests a browser-based call
- Quit while muted: the mic is live again afterwards. Kill the process while muted (Task Manager): the next launch shows "muted" correctly.
- Lock and unlock: mutes on lock and stays muted after unlock
- Unplug and replug a USB mic or webcam mic while muted: stays muted, and the dot stays correct
- Two monitors with different scaling: the dot position survives a monitor being disconnected
- Narrator on: "Muted" and "Live" are announced

Known gaps (not tested by the developer; say so in release notes if issues come in):
- Microsoft Teams (the free personal Teams works for a quick test, if possible)
- Discord (free; worth a quick test)
- Bluetooth headsets: the "call mode" (hands-free) mic is a separate device. This is the most likely place for bugs.

## Definition of done for v1.0
- Hotkey toggles mute in Zoom and Google Meet within 100 ms (Teams and Discord if tested)
- The dot stays correct when muting from inside Teams, with the Windows sound settings, and when unplugging and replugging a USB headset
- The dot is invisible in a Teams or Zoom screen share
- Works across 2+ monitors with different scaling
- Clean MSIX install and uninstall; WACK passes

## Building
- Quick run (unpackaged, framework-dependent): `dotnet run --project src\YoureOnMute`. Don't `dotnet build` the .sln: the `.wapproj` needs Visual Studio's MSBuild.
- MSIX: open `YoureOnMute.sln` in Visual Studio 2026 and set `YoureOnMute.Package` as the startup project, or run VS MSBuild: `MSBuild.exe YoureOnMute.sln /restore /p:Configuration=Debug /p:Platform=x64`. That produces an x64 + ARM64 `.msixbundle` with the .NET runtime bundled (self-contained).
- The package identity in `Package.appxmanifest` (`10xT.YoureOnMute`, `CN=10xT`) is a placeholder until the name is reserved in Partner Center (VS: Publish › Associate App with the Store).
- `src/YoureOnMute.Package/Images/`, `art/Tray-*.ico` and `art/YoureOnMute.ico` are generated placeholders: replace them with the files from `YoureOnMute-icons.zip`, keeping the same names.

## Working approach
v1.0 is built in small, testable steps. Build and run after each step before moving on.
