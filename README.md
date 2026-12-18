# Freefall Notch for Windows

Press **Ctrl + Alt + F**, say **“Open Calculator”**, and pause. Windows handles this command locally, even without an AI account. For more complex tasks, pick an app and ask Freefall to work inside it.

An independent Windows 11 companion for [Freefall](https://github.com/walidboulanouar/freefall), built with WPF and Windows speech recognition. Freefall supplies the agent and Windows client. This experimental project is unaffiliated with OpenAI or the Freefall maintainers.

<img src="notch-preview.png" width="408" alt="Freefall Notch with speech input, Dry-run and Background modes, and an application picker">

## Getting started

1. Install the [Freefall 0.3.0 Windows x64 MSI](https://github.com/walidboulanouar/freefall/releases/tag/v0.3.0). The upstream preview is unsigned. Check its published SHA-256 before installing. This launcher looks for Freefall under Program Files or the current user's LocalAppData Programs folder.
2. Use **Code → Download ZIP** and extract the source. Open 64-bit Windows PowerShell in the extracted folder and run the build below. It uses the Windows .NET Framework compiler, WPF and System.Speech.
3. Double-click **FreefallNotch.exe**. Click the notch at the top of the primary display to expand or collapse it. Settings includes an optional start-at-sign-in switch and Quit.

~~~powershell
.\build.ps1
~~~

Tested on Windows 11 x64 with the English (US) desktop recognizer. You can also type commands. If another app owns the shortcut, click **Speak**.

## Things to try

| Command or mode | What happens |
| --- | --- |
| “Open Notepad”, “Open Calculator”, “Open File Explorer” | Launches that Windows app locally |
| “What time is it?” or “Open settings” | Shows local time or opens notch settings |
| Offline demo | Exercises the installed client and brain with a scripted model and synthetic frames |
| Dry-run | Plans a task without clicking or typing |
| Background | Allows Freefall to act inside one selected app after confirmation |

Clear voice commands submit after a pause. Turn that off in Settings to review every transcript. Lower-confidence speech always waits for review. Optional spoken replies use the local Windows voice.

For AI tasks, choose a provider in Settings, check the suggested model ID against the vision models your account supports, and supply your own key. Select an open app and start with **Dry-run**. Try asking “Where would you type a heading?” in a disposable Notepad document. Switch to **Background** to allow actions. Press **Esc twice** during a running task to stop Freefall.

The Windows preview disables Drive. This is single-command dictation. Continuous conversation and unrestricted desktop control are unavailable. Provider-backed tasks and real input are unverified. Model usage may cost money.

## Privacy and removal

- Speech recognition runs on demand. Command text is passed as a process argument, which local monitoring tools may see. Keep secrets out of commands.
- Before an AI task the launcher starts the bundled service on loopback, verifies its owner proof and shows the reported recipients. Approval allows screenshots, app text and your command to be shared. Freefall targets the topmost matching instance. Close sensitive windows of that app first.
- Settings use Windows DPAPI for the signed-in user. The key reaches the local brain through its environment. Select **Offline** and save to clear the stored key.
- To remove the companion, turn off sign-in launch, save, quit, then remove the executable and %LOCALAPPDATA%\Programs\Freefall\notch.dat. The upstream installation is separate.

## Testing and contributing

Run the smoke test from a writable checkout with Freefall installed. It renders the example panel, recognizes synthetic speech and exercises the fake provider. It writes notch-test.txt and replaces notch-preview.png. No microphone, real screen, API key or input injection is required.

~~~powershell
.\test.ps1
~~~

Issues and PRs are welcome. Include your Windows build, Freefall version and reproducible steps with private details removed.

## Credits

The interface draws on the [Freefall macOS popover](https://github.com/walidboulanouar/freefall/tree/main/app). Thanks to the Freefall contributors for the client, brain and design reference. The engine is installed separately. See [MIT license](LICENSE).
