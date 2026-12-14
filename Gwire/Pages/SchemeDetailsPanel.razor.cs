using Gwire.Services;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages;

/// <summary>
/// The scheme editor's details panel: scheme name, description, and tags.
/// </summary>
public partial class SchemeDetailsPanel
{
    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;
}
