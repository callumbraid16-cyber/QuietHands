using UnityEditor;

namespace QuietHands.EditorTools
{
    /// <summary>Opens the page where the project is linked to a Unity account, which online rooms need.</summary>
    public static class OpenServices
    {
        [MenuItem("Quiet Hands/Link online rooms")]
        public static void Run() => SettingsService.OpenProjectSettings("Project/Services");
    }
}