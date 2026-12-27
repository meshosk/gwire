using Gwire.Components.Dialogs.SearchDialog;
using Gwire.Models;
using Gwire.Models.Pairs;
using Gwire.Services;
using Gwire.UndoRedo;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages;

/// <summary>
/// The scheme editor's state and history, cascaded from <see cref="SchemeEditor"/> to the toolbar, the details panel,
/// the renderers and the dialogs, so they do not take the circuit, zoom, and source-ground pairs as parameters or inject
/// the history themselves. Changes that are not recorded in the history go through <see cref="ChangeState"/>; it runs
/// <c>changed</c>, created with the page as receiver, so the page and every component that takes this context re-render.
/// Actions recorded in the history re-render the page through <see cref="UndoRedoService.UndoRedoHistoryWrapper.Changed"/>.
/// </summary>
public class CascadingSchemeEditorContext(SchemeEditorState state, UndoRedoService.UndoRedoHistoryWrapper history,
    SearchOptions<GwirePartInfo> partSearchOptions, GwirePartsService gwireParts, EventCallback changed)
{
    /// <summary>The scheme, the selection, the zoom, and the source-ground pairs.</summary>
    public SchemeEditorState State { get; } = state;

    /// <summary>The scheme editor history. Use it directly for freezing and for recording a drag that is already applied.</summary>
    public UndoRedoService.UndoRedoHistoryWrapper History { get; } = history;

    /// <summary>
    /// The page's root editor element (set by the page with <c>@ref</c>), for JavaScript interop of other components:
    /// zoom and PDF export in the toolbar.
    /// </summary>
    public ElementReference EditorElement { get; set; }

    /// <summary>The options of the "Add part" search dialog rendered by the page; created once and reused.</summary>
    public SearchOptions<GwirePartInfo> PartSearchOptions { get; } = partSearchOptions;

    /// <summary>Whether the "Add part" search dialog is shown.</summary>
    public bool PartSearchIsShown { get; set; }

    /// <summary>Whether the history has entries or the scheme name, description, or tags differ from when the scheme was set.</summary>
    public bool HasUnsavedChanges => History.HasEntries
        || State.Circuit.Name != State.UnchangedSchemeDetails.Name
        || State.Circuit.Description != State.UnchangedSchemeDetails.Description
        || !State.Circuit.Tags.SequenceEqual(State.UnchangedSchemeDetails.Tags);

    /// <summary>
    /// Applies the action and records it as one undoable change. Does nothing while the history is frozen.
    /// </summary>
    /// <returns>True when the action was applied.</returns>
    public bool ExecuteAction(IUndoableAction action)
    {
        if (History.IsFrozen)
        {
            return false;
        }

        action.Redo();
        History.addRedoAction(action);
        return true;
    }

    /// <summary>
    /// Runs a change that is not recorded in the history (view toggles, details panel) and re-renders the page.
    /// </summary>
    public Task ChangeState(Action<SchemeEditorState> change)
    {
        change(State);
        return changed.InvokeAsync();
    }

    /// <summary>
    /// Replaces the scheme (new, imported, opened from the repository, or created by the AI bridge), clears the history,
    /// and resets the measurement pair, the analysis overlays, and the selection. Remembers the scheme as the last opened.
    /// </summary>
    /// <param name="circuit">The new scheme.</param>
    /// <param name="source">The repository or local scheme it was opened from, or null.</param>
    public async Task SetCircuit(Circuit circuit, GwireSchemeInfo? source)
    {
        // A scheme saved locally keeps the coil colors the user chose.
        if (source is not { IsLocal: true })
        {
            var partIndex = 0;
            foreach (var part in circuit.Parts.OfType<CircuitPart>().Where(part => part.ConnectionPairs.OfType<CoilPair>().Any()))
            {
                part.SetCoilColors(partIndex++);
            }
        }

        History.Clear();
        await ChangeState(state =>
        {
            state.LastOpenedRestored = true;
            state.Circuit = circuit;
            state.Source = source;
            state.UnchangedSchemeDetails = (circuit.Name, circuit.Description, circuit.Tags.ToArray());
            state.SourceGroundPairs.Clear();
            state.SourceGroundPairs.Add(new SourceGroundPair());
            state.ShowSourceGroundPair = false;
            state.ShowSignalMode = false;
            state.HiddenSignalParts.Clear();
            state.SelectedPart = null;
        });
        await gwireParts.SetLastOpenedSchemeAsync(source);
    }

    /// <summary>
    /// Saves the scheme locally (toolbar, AI bridge) and clears the history, so it has no unsaved changes. The share link
    /// is no longer available, because the local scheme can differ from the repository one.
    /// </summary>
    /// <exception cref="IOException">The storage is not available or full; the scheme and the history stay.</exception>
    public async Task SaveLocallyAsync()
    {
        GwireSchemeInfo saved;
        History.Freeze();
        try
        {
            saved = await gwireParts.SaveSchemeAsync(State.Circuit);
        }
        finally
        {
            History.Unfreeze();
        }

        History.Clear();
        await ChangeState(state =>
        {
            state.Source = saved;
            state.UnchangedSchemeDetails = (state.Circuit.Name, state.Circuit.Description, state.Circuit.Tags.ToArray());
        });
        await gwireParts.SetLastOpenedSchemeAsync(saved);
    }

    /// <summary>Adds a cable (toolbar, canvas context menu).</summary>
    public void AddCable(Point? position = null) =>
        ExecuteAction(AddPartAction.CreateCable(State.Circuit, State, position));

    /// <summary>Shows or hides the measurement pair (toolbar, canvas context menu).</summary>
    public Task ToggleSourceGroundPair() => History.IsFrozen
        ? Task.CompletedTask
        : ChangeState(state => state.ShowSourceGroundPair = !state.ShowSourceGroundPair);

    /// <summary>
    /// Opens the "Add part" search dialog and adds the chosen part (toolbar, canvas context menu).
    /// </summary>
    public async Task SearchPartsAsync(Point? position = null)
    {
        if (History.IsFrozen || PartSearchIsShown)
        {
            return;
        }

        await ChangeState(_ => PartSearchIsShown = true);
        var selectedPart = await PartSearchOptions.Result;
        if (selectedPart is null)
        {
            return;
        }

        ExecuteAction(AddPartAction.CreatePart(State.Circuit, State, selectedPart.Part, position));
    }
}
