using UnityEngine;

namespace HundoBuddy;

/// <summary>
/// A flat sheet of a model that shines by itself, such as a sign on a key. All copies of a model share their materials, so
/// each sheet gets a colour of its own from a property block. The graphics card only hears of it when it changes.
/// </summary>
internal sealed class LightSheet
{
    private static readonly int Colour = Shader.PropertyToID("_Color");
    private static readonly MaterialPropertyBlock Block = new();

    private readonly Renderer _sheet;
    private Color _shown = new(-1f, 0f, 0f);

    public LightSheet(Transform sheet) => _sheet = sheet ? sheet.GetComponent<Renderer>() : null;

    /// <param name="colour">Black hides it.</param>
    public void Show(Color colour)
    {
        if (!_sheet || colour == _shown)
        {
            return;
        }
        _shown = colour;
        _sheet.enabled = colour.maxColorComponent > 0.01f;
        _sheet.GetPropertyBlock(Block); // The light of the place is in there, too.
        Block.SetColor(Colour, colour);
        _sheet.SetPropertyBlock(Block);
    }
}
