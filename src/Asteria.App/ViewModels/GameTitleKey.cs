namespace Asteria.App.ViewModels;

// Search and local lists share the same title rules. A title with no letters or
// digits still needs a stable local identifier for the user's collection.
internal static class GameTitleKey
{
    public static string Normalize(string title) => Core.Helpers.GameTitleKey.Normalize(title);

    public static string ForLibrary(GameCardViewModel card) =>
        card.TitleKey.Length != 0 ? card.TitleKey :
        card.IsSavedPlaceholder ? card.Id["saved_".Length..] : "#" + card.Id;
}
