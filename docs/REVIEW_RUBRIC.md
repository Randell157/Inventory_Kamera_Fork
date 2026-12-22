# Review rubric

A fresh reviewer checks a change against this rubric before the change is reported as finished.

## When it runs

- Plan and release steps.
- Any change to OCR or the scrapers (`InventoryKamera/scraping/`).
- Small fixes skip it.

## How it runs

1. Start a subagent that has not seen the coding conversation. Give it only the step's text (its plan and "finished when" checks), the output of `git diff`, and this file.
2. It answers every rubric line with **pass**, **fail** or **n/a**, plus the evidence it used (a command's output, or a file and line).
3. It also lists bugs and missed cases, and looks in particular for:
   - screen sizes and aspect ratios the change doesn't handle;
   - looks (Classic, Advanced, Simple) the change doesn't handle;
   - static state in `GenshinProcesor`;
   - code that C# 7.3 / .NET Framework 4.7.2 can't compile or run.
4. Check each finding against the code, since the reviewer can be wrong, and fix the ones that hold up. One round is normal; do a second only for a release or a risky change, and never more than two. If anything still fails after that, stop and report what fails and why.
5. If the reviewer flags something that was intended, explain the choice in the report instead of changing it.

## Rubric

Lines marked *(CLAUDE.md)* check a rule written in `CLAUDE.md`. That file holds the wording, so read the rule there.

**Code**
- The solution builds with the command in *(CLAUDE.md, Build)*. Build Debug if the user has the app open.
- Tests pass in **both** Debug and Release *(CLAUDE.md, Build)*. Name every skipped test. Tests that need `IK_TEST_IMAGES` skip without it, and a pass with those skipped proves less.
- New or changed logic has a test. An OCR fix has a test that reads the failing screenshot from `IK_TEST_IMAGES` *(CLAUDE.md, Testing)*.
- Tests that touch `GenshinProcesor` use the `MaterialQuantityTests` isolation sandbox *(CLAUDE.md, Build)*.
- Wrong lookup data is fixed in `data/DatabaseManager.cs`, not in the generated JSON *(CLAUDE.md, Where things are)*.

**Scope and compatibility**
- The change does what the step's plan says and nothing beyond it.
- GOOD export stays compatible: field names, value formats and the file name pattern are unchanged unless the plan says otherwise. Other tools read these files.
- `LICENSE` and the credits are intact, and adapted code is credited *(CLAUDE.md, Rules)*.

**Behavior**
- Every "finished when" check the agent can do offline was done, with its result.
- Checks that need a live scan are listed for the user, with what to look for in the log or export.

**Safety and docs**
- The diff holds no screenshots, logs, exports, local paths or in-game names from the user's account *(CLAUDE.md, Build and Where things are)*.
- Every user-visible change has a line in the README's changes section *(CLAUDE.md, Rules)*.
