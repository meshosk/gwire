# TODO

## Replace `CircuitPart.Id` with `CatalogId`

`CircuitPart.Id` is a `Guid` stored in the part JSON. `Clone()` and part export keep it, so parts in the
catalog can end up sharing one id (the Gibson humbucker and the three single coil parts in
gwire-parts-catalog all have `811a3317-f90b-49a3-b6ff-2d630657856e`). The id is only used to identify a part
in the catalog, so it should be a catalog id instead:

- Repository parts: the part's file name from the catalog parts index (unique by itself).
- Local parts (saved locally in the part editor, or created by `create_part`): assigned when saved to the catalog.
- Not stored in part JSON or `.scheme.json`; the old `id` is ignored when loading.
- Decide where to keep it: a `[JsonIgnore]` property on `CircuitPart` set only by `GwirePartsService`, or a
  map in `GwirePartsService`.

Current uses of `Id` to switch over:

- `GwirePartsService.SavePart` (find an existing part to replace)
- `PartEditorToolbar.SavePartToService` (repository part is saved as a copy with a new id)
- AI bridge `partId` in `search_parts`, `get_part`, `add_part`, `create_part` (`AiBridgeCommands.cs`)
