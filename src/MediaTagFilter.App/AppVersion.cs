using System.Reflection;

namespace MediaTagFilter;

public static class AppVersion
{
    public static string Current
    {
        get
        {
            var info = typeof(AppVersion).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion;
            if (string.IsNullOrWhiteSpace(info))
                return "0.1.6";

            var plus = info.IndexOf('+');
            return plus >= 0 ? info[..plus] : info;
        }
    }
}
