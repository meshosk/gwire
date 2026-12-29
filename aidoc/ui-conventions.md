# UI and Blazor conventions

Patterns already used in the code. Binding rules (member order, async, line endings, language)
are in [AGENTS.md](../AGENTS.md) and win where they overlap. Related:
[js-interop.md](js-interop.md), [vendored-libraries.md](vendored-libraries.md).

## Files per component

- `Name.razor` markup (only trivial code), `Name.razor.cs` logic (`public partial class`,
  `[Inject] private T Service { get; set; } = default!;`), `Name.razor.css` scoped styles
  (global ones in `wwwroot/css/app.css`), optional `Name.razor.js` module.
- New `.razor` folders under `Components/` may need an `@using` in `_Imports.razor`.

## Styling and icons

- Prefer Bootstrap classes (`btn btn-sm btn-outline-primary`, `d-flex gap-2`, `card`) over custom CSS.
- Before writing custom markup, CSS, or JS, look for an existing solution in Blazor and the vendored
  libraries ([vendored-libraries.md](vendored-libraries.md)): a component, plugin, or utility class.
  Use it when it covers the need; custom code only fills the gaps, and the proposal says which gaps.
- Icons: Font Awesome `<i class="fa-solid fa-…" aria-hidden="true"></i>`; Material Design Icons
  `<i class="mdi mdi-…">` only for electronic symbols Font Awesome lacks.
- Icon-only buttons have `title` and `aria-label`; toggle buttons set `aria-pressed`.

## Component patterns

- **Availability** is a boolean: `disabled="@editorContext.History.IsFrozen"` on the page / `Disabled="@Context.History.IsFrozen"` in components (scheme editor).
- **Two-way binding**: `[Parameter] T Value` + `EventCallback<T> ValueChanged`, used as
  `@bind-Value` (`IsSelected` on renderers). `@ref` only for DOM/JS.
- **Cascading context**: part editor components read the edited part and the selection from the cascading
  `CascadingPartEditorContext.Model` and change them with `ChangeModel` or `Select`, instead of
  parameters ([part-editor.md](part-editor.md#changing-the-model)). Scheme editor components read
  the circuit, pairs and zoom from the cascading `CascadingSchemeEditorContext.State` and run undoable
  actions with `ExecuteAction` ([scheme-editor.md](scheme-editor.md#renderers)).
- **Model events from a parameter**: in `SetParametersAsync` save the old value, await the base,
  resubscribe only if the reference changed, unsubscribe in `Dispose`
  (see `CircuitPartRenderer.SetParametersAsync`).
- **Dispose** JS objects, `DotNetObjectReference`s, and event subscriptions.

## Dialogs, messages, and search

- Dialog: `var result = await DialogService.OpenAsync<PartRotationDialog, int>(dialog => dialog.Rotation = …)`,
  then check `result.WasCanceled` (Cancel, Esc, a click next to it, leaving the page; `Value` is then the default of its type).
  A dialog implements `IDialog<TResult>` by inheriting `DialogBase<TResult>`, gets its input in plain properties (not
  `[Parameter]`) that the lambda sets before it is shown, and calls `CloseAsync(value)` or `CancelAsync()`. It only
  returns values: changing the model, saving, and freezing the history belong to the code that waits for the result.
- Waiting for something: `<LoadingNotice Visible="…" Title="…" Text="…" />`. It has no buttons and returns nothing, so it is not a dialog.
- A button that opens a dialog directly checks `DialogService.IsOpen`, so a double click does not open it twice. Properties of a
  dialog need a default, because it renders once before the lambda sets them.
- Toast: `MessageService.Show(title, text, MessageType.…)`.
- Confirm: `(await ConfirmationService.ShowAsync(title, text)).Value == ConfirmationResult.YES`; a cancel has the value `NO`.
- Notice with only OK: `await ConfirmationService.ShowNoticeAsync(title, text)`.
- Pick from a list: `DialogService.OpenAsync<SearchDialog<GwirePartInfo>, GwirePartInfo>(dialog => dialog.Options = …)`; every
  opening starts empty. Options for parts and schemes: `GwireParts.CreatePartSearchOptions(title)` / `CreateSchemeSearchOptions()`,
  for other lists `new SearchOptions<T>(relevance, text)`. `IsLocalFunc` adds the All / Online / Local switch and the source
  badges, `DeleteFunc` a trash button for local items; the dialog only calls it and refreshes the list.
- A dialog can open over another one (a confirmation over the search); `confirmation-modal.js` moves the focus to the upper one
  and darkens the lower one.
- SVG context menu: `<SvgContextMenu Target="#selector">` with `SvgContextMenuItem` and
  `SvgContextSubmenu`, rendered through the `svg-context-menu` section in the canvas.
- Tags: `<TagPicker @bind-TargetCollection="…" AllTagsCollection="GwireParts.Tags" />`. It reports
  changes as a new list; the part editor binds with `:get`/`:set` and `ChangeModel` so they are undoable.
  With `@bind-TextTerms` it becomes a search filter (`#` suggests tags, other text is added as a text term);
  `SearchDialog` uses it this way.
