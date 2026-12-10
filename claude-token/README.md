# AI quotas without opening a CLI

An add-on for Windows that works with the official PhoneBox as well as this fork. PhoneBox reads quotas only, so none of
this uses your model quota.

| Quota | Do you need to keep a CLI open? |
|---|---|
| Codex | No. In PhoneBox Settings, tick **Read live Codex quotas with the Codex CLI** |
| Antigravity | No. `agy` only has to be installed and signed in; PhoneBox runs it itself |
| Claude | Not open, but PhoneBox reads Claude Code's sign-in, which expires after a few hours. The script below is meant to renew it for you |

## Claude: renew the sign-in automatically

> [!IMPORTANT]
> **Status: experimental.** The script and the scheduled task run without errors, and the command uses no quota. It has
> **not yet been confirmed** that it renews a sign-in that has expired. Check the log after your first expiry.

PhoneBox cannot use the Claude desktop app's sign-in. It reads the one Claude Code keeps, and shows "Token expired" once
that runs out. Every 15 minutes this task checks the expiry time, and when the sign-in is about to run out it runs
`claude -p /usage`, which asks for your usage numbers without sending anything to a model.

The script reads only the expiry time from the credentials file. It never writes that file, and sends it nowhere.

### Install

1. Install [Claude Code](https://code.claude.com) and sign in once.
2. Download [renew-claude-token.ps1](renew-claude-token.ps1) and [add-claude-token-task.ps1](add-claude-token-task.ps1)
   into the same folder. Keep them there: the task runs the script from that folder.
3. In PowerShell, in that folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\renew-claude-token.ps1 -Force
```

4. Open `renew-claude-token.log`. The new line should say `error=False turns=0`. If `turns` is not 0, your Claude Code
   sent `/usage` to the model: update Claude Code and do not install the task. Tested with Claude Code 2.1.341.
5. Add the task:

```powershell
powershell -ExecutionPolicy Bypass -File .\add-claude-token-task.ps1
```

### Check that it works

After the sign-in has expired once, look at the last line of `renew-claude-token.log`:

| Last line | Meaning |
|---|---|
| The time after `->` is later than the one before it | Renewed |
| Both times are the same, or the line starts with `failed` | Not renewed: run `claude` once by hand |
| No new line | Something else renewed it first, or the computer was off |

### Remove

```powershell
powershell -ExecutionPolicy Bypass -File .\add-claude-token-task.ps1 -Remove
```

## Antigravity notes

- With Antigravity 2.39, PhoneBox 0.11.0 cannot read quotas from the desktop app
  ([#1535](https://github.com/ersinkoc/phonebox/issues/1535)), so it uses `agy`.
- If one read fails, the official PhoneBox 0.11.0 waits 30 minutes before trying again. This fork's
  [PC program](https://github.com/404raishin/phonebox/releases) waits 3 minutes, and 30 only when `agy` asks you to sign
  in. To retry now (at least a minute after the failure):

```powershell
Invoke-RestMethod -Method Post http://127.0.0.1:8765/api/refresh
```
