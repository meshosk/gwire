using Gwire.Models;
using Gwire.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using System.Text;

namespace Gwire.Pages.PartEdit;

/// <summary>
/// The Part tab of the part editor: name, description, value text, size, tags, and SVG background.
/// </summary>
public partial class PartPropertiesTab
{
    #region cascade&inject&params

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [Inject]
    private MessageService MessageService { get; set; } = default!;

    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    #endregion

    private CircuitPart Part => Context.Model.EditedPart;

    private Task SetCustomTextEnabled(bool enabled) =>
        Context.ChangeModel(editor => editor.EditedPart.CustomTextValue = enabled ? "value" : null);

    /// <summary>
    /// Sets the SVG background (empty removes it) and resets its position and rotation, as one undoable edit.
    /// </summary>
    private Task SetSvg(string svgMarkup) => Context.ChangeModel(editor =>
    {
        editor.EditedPart.SvgMarkup = svgMarkup;
        editor.EditedPart.SvgLocalPosition = new Point();
        editor.EditedPart.SvgRotation = 0;
    });

    private async Task ImportSvgAsync(InputFileChangeEventArgs eventArgs)
    {
        try
        {
            await using var stream = eventArgs.File.OpenReadStream();
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var svgMarkup = await reader.ReadToEndAsync();
            if (!svgMarkup.Contains("<svg", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The selected file does not contain an SVG image.");
            }

            await SetSvg(svgMarkup);
            MessageService.Show("SVG background imported", "SVG background imported successfully.", MessageType.Success);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            MessageService.Show("SVG import failed", exception.Message, MessageType.Danger);
        }
    }
}
