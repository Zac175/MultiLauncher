# MultiLauncher

Opens all your Battle.net accounts at once. Each account gets its own launcher
window, already signed in.

It is one Windows program, `MultiLauncher.exe`. Nothing to install. It can run by
itself a few seconds after you log into Windows, or when you click a button.

- Any number of accounts. Add, remove and reorder them in the window.
- Two ways to sign in, chosen per account: a saved session (no password), or
  typing the email and password for you.
- Emails and passwords are stored encrypted. Nothing that names an account is
  written to disk in readable form: not in the settings file, not in the log.
- Can run at Windows login, quietly, with no console window.
- Never touches your games. It only uses Battle.net's own remembered-accounts
  list and its own "allow multiple instances" setting.

This is a fan-made tool. It is not made by, endorsed by or affiliated with
Blizzard Entertainment. Battle.net is a trademark of Blizzard Entertainment.

---

## Download

Get [`MultiLauncher.exe`](MultiLauncher.exe) from this page (open the file, then
the download button) and put it in any folder.

The exe is not code-signed, so the first time you run it Windows may show
"Windows protected your PC". Click **More info**, then **Run anyway**. If you
would rather not trust a download, build it yourself (see the end of this page).

Needs Windows 10 or 11 and the Battle.net desktop app. .NET Framework 4.8 comes
with Windows 10 and 11.

---

## Updates

From version 1.1.0 the app looks for a new version each time its window opens.
If there is one it asks first. Say yes and it downloads the new
`MultiLauncher.exe`, swaps itself and reopens; your accounts and settings stay
as they are. Say no and nothing changes.

- **Options > Check for updates** looks right now and tells you the result.
- Untick **Check for a new version when this window opens** to turn it off.
- Runs at Windows login and from the desktop shortcut never check.
- If you have 1.0.0, download 1.1.0 from this page once. It updates itself from
  then on.

What goes over the internet: the app reads this page's `CHANGELOG.md` from
GitHub, and downloads the exe from GitHub when you say yes. Nothing is sent.
A download is only used when its own version details say it is MultiLauncher
and newer than the one you have.

---

## Quick start

1. Double-click `MultiLauncher.exe`.
2. In Battle.net, turn on **Settings > App > "Allow multiple instances of
   Battle.net"**. The *Setup* list in the bottom-left corner of MultiLauncher
   checks this for you; click a line there for help. While you are in Battle.net,
   untick **"Launch Battle.net when you start your computer"** so MultiLauncher
   is the only thing that opens it.
3. Add your accounts with **Add account** and pick how each one signs in (see
   below). If Battle.net already remembers some accounts, **Import from
   Battle.net** adds them in one click.
4. Under **Options**, tick **Run at Windows login** if you want that.
5. Click **Launch all** to try it. A "Ready check" window ticks each account off
   as its launcher comes up.
6. An account you do not want opened every time (one someone lends you, an alt):
   edit it and tick **Only when I launch it myself**. Launch all, the desktop
   shortcut and the run at Windows login then leave it out, and the play button
   on its row opens just that one next to whatever is already open.

Changes are saved as you make them. There is no Save button.

---

## The two ways to sign in

### Type email and password (automatic, the default)

MultiLauncher opens the login window and fills it in. It reads the login page
through Windows' accessibility layer (the same thing screen readers use), so it
finds the real fields and links by name:

- If a "Welcome back" page shows a different account, it clicks **Switch account**.
- On the email page it enters the email and continues.
- On the password page it enters the password, ticks **Keep me logged in** and
  logs in.

If you use an authenticator you still approve the prompt on your phone.

The typed sign-in does not depend on what Battle.net remembers, so a new account
starts on it.

### Saved session (no password)

MultiLauncher puts the account first in Battle.net's remembered-accounts list and
opens a new Battle.net window, which signs itself in with Blizzard's own "Keep me
logged in" token. Nothing is typed and no password is stored.

This only works while Battle.net itself remembers the account in its own
settings file, and Battle.net does not always keep that list, even with
accounts signed in. When an account is not remembered:

- if a password is saved for it, MultiLauncher types the sign-in instead and
  says so in the log;
- if no password is saved, the account is skipped, and the log says to enter
  the password and pick the typed sign-in.

---

## What is stored, and how

Everything MultiLauncher keeps is in `%LOCALAPPDATA%\MultiLauncher`:

| File | What it holds |
| --- | --- |
| `config.xml` | Your settings. Account emails and passwords are encrypted. Labels, timings and options are plain. |
| `launch.log`, `launch.prev.log` | What the last two runs did. Accounts are named by their label or their position ("account 2"). Emails, phone-number logins and BattleTags are removed from every line before it is written. |
| `bnet-config.original.bin`, `bnet-config.lastrun.bin` | Encrypted copies of Battle.net's own settings file, taken before it is changed. **Undo B.net changes** puts one back. |

How it is protected:

- **Encryption** is Windows DPAPI, tied to your Windows user on this PC. Copying
  the files to another PC or another Windows user gives nothing readable; you
  just enter the accounts again there.
- **A saved password is never shown again.** The edit window starts with an empty
  password box. You can replace the password or forget it, not read it back.
- **Typing only goes to Battle.net.** Before the email or password is entered, and
  again before Enter is pressed, MultiLauncher checks that the window in front
  belongs to the Battle.net it just opened. If it is not, nothing is typed.
- **The clipboard.** The normal typed sign-in pastes the text. It is on the
  clipboard only for that paste, is marked so Windows keeps it out of clipboard
  history (Win+V) and does not sync it to other devices, and is cleared straight
  after. **Fast mode** does not use the clipboard at all.
- **Hide emails** shows shortened emails (`j***@g***.com`) in the
  account list and keeps them out of the edit window, for when your screen is
  being shared.

What it can not protect against: a program already running as you on your PC can
ask Windows to decrypt the same data, the same as with any password saved by a
browser. Battle.net itself keeps your remembered account names in readable text
in `%APPDATA%\Battle.net\Battle.net.config`; that file is Blizzard's and is left
as it is.

---

## How it works

Battle.net keeps its remembered accounts in
`%APPDATA%\Battle.net\Battle.net.config` under `Client.SavedAccountNames`, and
signs into whichever account is first in that list. It also has a built-in
"Allow multiple instances" setting.

For each account, in your order:

- **Saved session:** put the account first in the list, start a new Battle.net,
  wait for its window, go to the next.
- **Typed:** empty the list so a fresh login window appears, start a new
  Battle.net, put the list back, fill in the login.

When it is done it puts your main account back at the front.

Only that one value in Blizzard's file is ever edited. The rest of the file is
left byte for byte as it was.

---

## Settings

The window has four sections, listed on the left.

**Accounts**: launched top to bottom. The first one is your default afterwards.
Each row has buttons to move it up or down, edit it, or remove it.
*Hide emails* is at the bottom.
While an account's Battle.net window is open (launched by this app), its row
says so and has two more buttons: minimize / bring back, and close. The two
buttons at the bottom do the same for every Battle.net window at once. They
act on the Battle.net windows only: your games keep running.

**Timing**

- *Wait after Windows login*: pause before starting, for runs at Windows login
  only. Default 10 seconds.
- *Between each account*: gap between one launcher and the next. Default 5
  seconds. Raise it on a slow disk if launchers sign into the wrong account.
- *Longest wait for a login page*: for typed sign-ins, the longest to wait for a login page to be ready.
  It acts as soon as the page is ready, so this is a limit, not a delay.
  Default 20 seconds.

**Options**

- *Battle.net location*: path to `Battle.net.exe`. Found automatically; use
  **Browse** if it is somewhere unusual.
- *Close open launchers before starting*
- *Do nothing if Battle.net is already running*
- *Restore my main account as default when done*
- *Run at Windows login*: adds a per-user startup entry. No admin rights needed.
- *Fast mode*: typed sign-ins are entered without bringing each window to the
  front, so all accounts sign in together.
- **Undo B.net changes** puts Battle.net's own settings file back to an earlier
  copy.
- **Clean up old versions** removes leftovers from older versions (see below).
- **Check for updates** looks for a new version now. The version you are running
  is shown next to it.
- *Check for a new version when this window opens*: on by default.

**Look**

- *Windows*: dark (the default) or light.
- *Colours*: every colour of the window is yours to change. Click one, drag in
  the square and the strip (or type its code) and press **Use**. Dark and light
  each keep their own. **Back to the look's own colours** undoes them all.

**Log**: what the last run did, and a button to open the data folder.

**Desktop shortcut** (on the Accounts section): makes a "MultiLauncher - launch
all" shortcut that closes open launchers and reopens every account.

Command line: `MultiLauncher.exe --launch` does the same as the shortcut,
`--startup` is the quiet run used at Windows login.

---

## Troubleshooting

**Only the first launcher opens.** "Allow multiple instances of Battle.net" is
off. Turn it on in Battle.net > Settings > App.

**All launchers signed into the same account.** Raise *Between each account*.

**A typed account did not sign in.** Open the **Log** section. It lists what was
on the login page at each step. Check the password, and raise *Longest wait for
a login page* on a slow PC.

**The log says "the login window is not in front - NOT typing".** Something else
took the keyboard while it was signing in. It tries three times. Run it again
and leave the PC alone for a moment, or turn on Fast mode.

**Nothing happens at Windows login.** Check `launch.log`. If there is none,
antivirus may have blocked the startup entry: add an exclusion or save again.

**An account asks for a full login now and then.** Blizzard sessions expire.
Sign in once with Keep me logged in ticked.

**Every account is skipped as "isn't in Battle.net's remembered accounts".** The
log's top lines say whether Battle.net keeps a remembered list at all. If it
does not, saved sessions can not work on that PC: edit each account, enter its
password and pick the typed sign-in.

---

## Is this allowed?

Running several of your own Battle.net accounts at once is something Blizzard
supports with its own "Allow multiple instances" setting. What Blizzard prohibits
in World of Warcraft is input broadcasting: software that sends one key press to
several game clients. MultiLauncher does not do that and has no code for it. It
never touches game files, memory or gameplay. Rules can change, so check
Blizzard's current terms yourself.

---

## Uninstall

Untick **Run at Windows login**, delete the desktop shortcut if you
made one, delete `MultiLauncher.exe`, and delete the `%LOCALAPPDATA%\MultiLauncher`
folder.

---

## Coming from Battalion, and tidying up old copies

This app used to be called Battalion. The first time MultiLauncher runs it brings
your accounts and settings over and encrypts the emails.

It then offers to clean up what older versions left behind (also under
**Options > Clean up old versions**):

- `Battalion.exe`, its `.config` file and its shortcuts
- spare copies of MultiLauncher in the same folder as the one you are running
  (if the spare one you started is the newer build, it takes the place of
  `MultiLauncher.exe` and removes itself)
- the old Battalion settings folder, which kept emails in readable text
- Battalion's entry in Windows startup (MultiLauncher takes its place)

Programs and shortcuts go to the Recycle Bin. The old settings folder is deleted
for good. A file is only treated as one of these when its own version details
say it is Battalion or MultiLauncher; nothing else is touched.

---

## Building it yourself

The source is in [`source/`](source). It is C# for .NET Framework 4.8 with no
dependencies outside the framework.

On Linux with Mono (`mono-devel`, `mono-mcs`) and `llvm` (for `llvm-windres`):

```
bash source/build/build.sh      # writes source/dist/MultiLauncher.exe
bash source/tests/run.sh        # quick tests
bash source/tests/run.sh --engine   # also runs the launch engine against a fake Battle.net (about a minute)
```

On Windows, compile `source/src/*.cs` as a Windows application with any C#
compiler that targets .NET Framework 4.8, referencing `System.Windows.Forms`,
`System.Drawing`, `System.Security`, `System.Xml` and `Accessibility`.

### Putting out a new version

1. Raise the version in `source/src/AppPaths.cs` (`Version`) and in
   `source/build/app.rc`.
2. Add the new version at the top of [`CHANGELOG.md`](CHANGELOG.md), in the same
   shape as the entries there (a `# MultiLauncher 1.2.3: Title` line, the date on
   its own line, then `## Added` / `## Changed` / `## Fixed` lists).
3. Build, copy `source/dist/MultiLauncher.exe` over the one at the top of the
   repository, commit and push. The changelog and the exe go in the same push:
   the app reads the first line of `CHANGELOG.md` to learn the newest version,
   then downloads the exe from the main branch.

There is no release step. The download on https://zacaddons.com/ is the exe
on the main branch, and the version and its notes are read from `CHANGELOG.md`,
so the site follows a push by itself within a few minutes.

The app's name is set in one place: `AppName` in `source/src/AppPaths.cs` (plus
`NAME` in `build.sh` and the strings in `source/build/app.rc`).

Free to use and modify.

## Credits

The pictures on the buttons are [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons),
(c) Microsoft Corporation, used under the MIT licence (see `ICONS-LICENSE.txt`).
