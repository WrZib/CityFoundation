namespace CityFoundation.Services;

public static class SavePaths
{
    public static string DirectoryPath => System.IO.Path.Combine(AppContext.BaseDirectory, "Saves");
    public static string Automatic => System.IO.Path.Combine(DirectoryPath, "automatic.sav");
}
