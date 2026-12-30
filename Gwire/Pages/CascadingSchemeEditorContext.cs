using Gwire.Components.Dialogs.SearchDialog;
using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Services;
using Gwire.UndoRedo;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages;

/// <summary>
/// The scheme editor's state and history, cascaded from <see cref="SchemeEditor"/> to the toolbar, the details panel,
/// and the renderers, so they do not take the circuit, zoom, and source-ground pairs as parameters or inject
/// the history themselves. Changes that are not recorded in the history go through <see cref="ChangeState"/>; it runs
/// <c>changed</c>, created with the page as receiver, so the page and every component that takes this context re-render.
/// Actions recorded in the history re-render the page through <see cref="UndoRedoService.UndoRedoHistoryWrapper.Changed"/>.
/// </summary>
public class CascadingSchemeEditorContext(SchemeEditorState state, UndoRedoService.UndoRedoHistoryWrapper history,
    DialogService dialogs, GwirePartsService gwireParts, EventCallback changed)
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

    /// <summary>
    /// The cable being drawn in cable mode (<see cref="SchemeEditorState.CableModeEnabled"/>), or null. It is added to the
    /// scheme when it is finished; the history is frozen until then.
    /// </summary>
    public CablePart? DrawnCable { get; set; }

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

    /// <summary>Adds a cable centered on the position (canvas context menu).</summary>
    public void AddCable(Point position) =>
        ExecuteAction(AddPartAction.CreateCable(State.Circuit, State, position));

    /// <summary>
    /// Adds a cable at the center or, when another cable is there, at the nearest free place around it (toolbar). A place
    /// is taken when an end of the new cable would be less than 20 units from an end of another cable.
    /// </summary>
    public void AddCableNear(Point center)
    {
        var cableEnds = State.Circuit.Parts.OfType<CablePart>()
            .SelectMany(cable => cable.Points)
            .Select(point => point.LocalPosition)
            .ToArray();
        AddCable(FindFreePlace(center, place => cableEnds.Any(end => MathF.Abs(end.Y - place.Y) < 20
            && MathF.Abs(MathF.Abs(end.X - place.X) - AddPartAction.NewCableLength / 2) < 20)));
    }

    /// <summary>
    /// Returns the center or, when it is taken, the first free place around it: 8 places on a circle with radius 80,
    /// then on circles 80 larger.
    /// </summary>
    private static Point FindFreePlace(Point center, Func<Point, bool> isTaken)
    {
        var position = center;
        for (var place = 0; isTaken(position); place++)
        {
            var radius = 80 * (place / 8 + 1);
            // The circle is turned by a quarter of a step, so no two horizontal cables lie on the same line.
            var angle = (place % 8 + 0.25f) * MathF.PI / 4;
            position = new Point(center.X + radius * MathF.Cos(angle), center.Y + radius * MathF.Sin(angle));
        }
        return position;
    }

    /// <summary>Turns cable mode on or off (toolbar, C key).</summary>
    public Task ToggleCableMode() => ChangeState(state => state.CableModeEnabled = !state.CableModeEnabled);

    /// <summary>Switches new bend points between sharp and rounded (toolbar, B key).</summary>
    public Task ToggleRoundedBends() => ChangeState(state => state.RoundedBendsEnabled = !state.RoundedBendsEnabled);

    /// <summary>
    /// Finds the part point nearest to the position, at most 20 units away; a cable end placed there connects to it.
    /// </summary>
    /// <param name="position">Position in scheme coordinates.</param>
    /// <param name="preferred">The point that wins when another one is equally close.</param>
    public ConnectionPoint? FindNearestPartPoint(Point position, ConnectionPoint? preferred = null)
    {
        ConnectionPoint? nearest = null;
        var closestDistanceSquared = 20f * 20f;
        foreach (var candidate in State.Circuit.Parts.OfType<CircuitPart>().SelectMany(part => part.Points))
        {
            var candidatePosition = candidate.GetSchemePosition();
            var deltaX = position.X - candidatePosition.X;
            var deltaY = position.Y - candidatePosition.Y;
            var distanceSquared = deltaX * deltaX + deltaY * deltaY;
            if (distanceSquared <= closestDistanceSquared &&
                (nearest is null || distanceSquared < closestDistanceSquared || ReferenceEquals(candidate, preferred)))
            {
                closestDistanceSquared = distanceSquared;
                nearest = candidate;
            }
        }
        return nearest;
    }

    /// <summary>
    /// Shows or hides the measurement pair (toolbar, canvas context menu). When it is shown for the first time in the
    /// scheme, it is placed at the center.
    /// </summary>
    /// <param name="center">Center of the visible part of the canvas in scheme coordinates.</param>
    public Task ToggleSourceGroundPair(Point center) => History.IsFrozen
        ? Task.CompletedTask
        : ChangeState(state =>
        {
            state.SourceGroundPairs.ForEach(pair => pair.PlaceOnce(center));
            state.ShowSourceGroundPair = !state.ShowSourceGroundPair;
        });

    /// <summary>
    /// Opens the "Add part" search dialog and adds the chosen part centered on the position (canvas context menu).
    /// </summary>
    public async Task SearchPartsAsync(Point position)
    {
        if (History.IsFrozen || dialogs.IsOpen)
        {
            return;
        }

        var result = await dialogs.OpenAsync<SearchDialog<GwirePartInfo>, GwirePartInfo>(dialog =>
            dialog.Options = gwireParts.CreatePartSearchOptions("Add part"));
        if (result.Value is { } selectedPart)
        {
            ExecuteAction(AddPartAction.CreatePart(State.Circuit, State, selectedPart.Part, position));
        }
    }

    /// <summary>
    /// Opens the "Add part" search dialog and adds the chosen part at the center or, when another part is there, at the
    /// nearest free place around it (toolbar). A place is taken when the center of another part is less than 20 units from it.
    /// </summary>
    public Task SearchPartsNearAsync(Point center)
    {
        var partCenters = State.Circuit.Parts.OfType<CircuitPart>().Select(part => part.GetCenter()).ToArray();
        return SearchPartsAsync(FindFreePlace(center, place => partCenters.Any(other =>
            MathF.Abs(other.X - place.X) < 20 && MathF.Abs(other.Y - place.Y) < 20)));
    }
}
