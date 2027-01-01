# Editing a catalogue

The first version of LS2 lets authors edit the wording and description of existing strings. Identifiers and the group hierarchy are read-only. Developers and agents add, delete, rename and move strings and groups directly in the catalogue. LS2 picks up those changes while the file is open.

## Open a recent catalogue

Choose **Recent** next to **Open…** to reopen one of the last ten catalogues. The menu shows the full path with the folder in bold, so you can distinguish files with the same name in different projects. Opening a catalogue from the terminal also adds it to this list. A successful open moves that path to the top.

LS2 stores the paths in `LS2/recent.json` in your local application data directory. **Clear recent catalogues** removes the history and leaves your files and recovery copies alone.

## Saving

**Ctrl+S** saves the entire catalogue back to the open file. LS2 has no Save As command. Mark unsaved changes with an asterisk in the window title and highlight changed entries and their parent groups.

Before saving, [check for external changes](#external-changes) and stop if saving would overwrite unresolved work. Write the complete catalogue to a temporary file in the same directory, then replace the original atomically. If saving fails, keep the edits in memory and show the error. Mark the catalogue as saved only after the replacement succeeds.

LS2 resolves symbolic links when opening a catalogue. The window watches and saves the target file, leaving the links intact. Reopen the catalogue to follow a link that has since been redirected.

LS2 sessions on the same machine take turns saving a given target. Each session reads the latest file after acquiring the lock. External tools can still write independently. If LS2 cannot verify that the displaced file matches the snapshot it checked, it keeps a separate `.bak` file beside the catalogue and displays its location for review.

When closing a modified catalogue, offer **Save**, **Discard** and **Cancel**. Keep the catalogue open if the user cancels or saving fails.

### Crash recovery

Each session keeps its own recovery copy of unsaved work outside the project. Saving or discarding clears only that session's copy. On opening a catalogue, LS2 skips drafts owned by live windows and offers the most recent abandoned draft. Other abandoned drafts remain available on later opens. Restoring a draft checks for changes on disk before saving it.

## Undo and redo

Keep one undo history across the open catalogue for the current session. **Ctrl+Z** undoes the last local operation. **Ctrl+Y** or **Ctrl+Shift+Z** redoes it. Navigate to the affected entry when applying either command.

Group consecutive typing in the same field into a single operation. Saving preserves the history. Clear the modified indicator whenever the working copy matches the saved state.

External changes never enter the local undo history. Undoing a local edit must preserve unrelated changes made on disk. Closing the catalogue ends its undo history. Crash recovery restores unsaved work without persisting the undo stack.

## External changes

Keep the catalogue open while another editor, an agent or Git changes the file. LS2 should pick up changes without silently discarding work on either side.

Watch the catalogue path for writes, replacements, renames and deletions. Recheck the file when the application regains focus and immediately before saving, even if the watcher reported no changes. This covers tools that replace the entire file, including Git during a checkout or pull.

### Merge by string identifier

Compare three versions of each entry using its [full identifier](catalogue-format.md#groups-and-identifiers). **Original** is the last version shared by the editor and the file. **Yours** is the current working copy. **On disk** is the latest valid version read from the file.

| Change since the original | Result |
| --- | --- |
| Only the file changed | Refresh the entry, add it or remove it from the tree as appropriate. |
| Only you changed the entry | Keep your edit. |
| You edited one entry and the file changed another | Keep both changes automatically. |
| Both sides made the same edit | Accept it once without a conflict. |
| Both sides changed the same entry differently | Flag a conflict. |
| An entry you edited disappeared from disk | Flag a conflict and retain your draft for review. |

Compare the wording and author-edited metadata. A difference in automatic timestamps alone does not make identical edits conflict.

### Protect overlapping edits

If edits overlap, identify the affected keys, keep the local draft available to copy and prevent an unsafe save. Leave conflict resolution to external tools. Recheck the catalogue when it changes and allow the author to reload the resolved file without silently discarding drafts.

If a key disappears from disk, show the deletion explicitly and keep the draft available to copy before accepting the deletion. Do not recreate the key on save or undo. An external rename or move changes the identifier, so show the new key separately and leave the author in control of transferring any draft.

### Preserve work during refresh

If the file disappears temporarily or contains incomplete or invalid JSON, keep the last valid snapshot and all local edits. Retry the read. If the problem persists, show the error and protect the file from being overwritten. A missing file is not an empty catalogue.

Reapply the current search when wording changes on disk. Keep the selected entry if it still matches. If it drops out, clear the selection so typing cannot spill into another entry. Preserve the cursor position, expanded branches and undo history wherever possible. A refresh must not turn another writer’s changes into local edits.

## Reviewing changes with Git

The tree shows the number of strings in each group and its descendants. Coloured counts compare them with the last commit (`HEAD`). Green `+` means new, amber `~` means changed wording and red `−` means deleted. Zero change counts are hidden. Renaming a key counts as one deletion and one addition.

Turn on **Changes only** to filter the list to new, modified and deleted strings. Deleted strings appear in red after the current strings in both views. You can search for them by key or wording, even if an entire group was removed. The comparison uses the open catalogue's own Git worktree. It works on any branch and with a detached HEAD.

LS2 compares the wording currently in the editor, including unsaved edits, with the committed file. Staging a change leaves it visible. If you stage one version and keep editing, the latest wording wins. Once you commit that wording, it drops out of the list on the next refresh. LS2 checks on opening, when the window regains focus and every few seconds while the repository is available.

LS2 matches entries by full identifier. Changes to descriptions, timestamps, order and JSON formatting alone stay out of this view.

- **New** means the identifier is absent from the baseline. Show the current editable wording.
- **Modified** means the wording differs from the baseline. Show the previous wording alongside the current editable text.
- **Deleted** means a committed identifier is missing on disk. Select it to read or copy the last committed wording and description. If you had unsaved edits, LS2 keeps the draft visible for copying. Deleted rows are read-only and disappear when the deletion is committed.

When a file has never been committed at its current path, every string is **New**. A blue dot always means an unsaved edit, independently of Git. Reverting the wording to its committed value removes it from the filtered view even if you still need to save that edit.

Git access is read-only. Use external tools to stage, commit and resolve conflicts. If Git or a valid comparison is unavailable, LS2 disables the filter and keeps ordinary editing available.
