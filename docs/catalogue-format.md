# LS2 catalogue format

Each catalogue is one UTF-8 JSON file. The root contains the numeric format version `format`, the language tag `language` and the root group `strings`.

```json
{
  "format": 1,
  "language": "en-GB",
  "strings": {
    "wizard": {
      "greeting": {
        "text": "Ah, there you are. Welcome to my old tower. Well, one of them.\n\nLet’s get you started…",
        "updated": "2026-12-31T14:30:00Z"
      },
      "worker_lesson": {
        "upside_down": {
          "text": "Ah. I appear to have given you the plans upside down.",
          "description": "After Mara installs her first apprentice backwards.",
          "updated": "2026-12-31T14:32:00Z"
        }
      }
    }
  }
}
```

## Groups and identifiers

Any group, including the root, can contain both individual strings and child groups. In the example, selecting **Wizard** lists both `greeting` and `worker_lesson.upside_down`. Selecting **Worker lesson** lists only `upside_down`.

Join the names below `strings` with dots to get the full identifier, such as `wizard.worker_lesson.upside_down`. Each name must be non-empty, unique within its parent and free of dots.

A string entry has a string-valued `text` field. A group contains named objects, so even a group with a child named `text` is unambiguous. An individual entry cannot also have children.

## Wording and timestamps

Every entry requires `text` and `updated`. An optional `description` gives authors and translators context.

The editor displays actual line breaks in multiline text. Press Enter once for a new line or twice for a paragraph break. In the JSON file these appear as `\n` and `\n\n`. Preserve intentional blank lines and surrounding whitespace when saving.

Text may contain Markdown, such as `Read **the instructions** first.` LS2 preserves the markup as written. The consuming application decides whether to render it or display it literally.

Set `updated` to the UTC time of the save for new entries and changed wording. A change to a line break counts as a wording change. Preserve the timestamp for description-only edits, file formatting changes and text restored to its original value before saving.

## Parameters

Declare parameters directly in the wording. For example, the entry at `inventory.received` could contain the following fields.

```json
{
  "text": "You have received {quantity:int} × {name}.",
  "updated": "2026-12-31T14:32:00Z"
}
```

LS2 supports two parameter types. `{name}` defaults to `string` and is equivalent to `{name:string}`. Use `{quantity:int}` for an integer. If a value needs custom formatting, the caller supplies the formatted text as a string.

A parameter may appear more than once with the same type. Malformed placeholders, unsupported types, inline format specifiers and conflicting types for the same name are validation errors.

Double a brace to display it literally. For example, `{{name}}` displays `{name}`, while `{{{name}}}` displays the supplied name inside braces.

The [build tool](code-generation.md) generates a typed API such as `Ls.Inventory.Received(quantity, name)`. Parameters appear once each, in order of first appearance. The editor and CLI share the validation rules in `LS2.Core`. Both report the affected key and placeholder, including for hand-edited JSON. The CLI fails the build on invalid input.

## File layout

Preserve the author's ordering within each group. Use two-space indentation, consistent line endings and readable Unicode characters. Escape characters where JSON requires it.
