using System.Collections.Concurrent;
using System.Reflection;

namespace AIService.Prompts;

public static class PromptLoader
{
    private static readonly Assembly Assembly = typeof(PromptLoader).Assembly;
    private static readonly ConcurrentDictionary<string, string> Cache = new();

    public static string Load(string promptName)
    {
        return Cache.GetOrAdd(promptName, name =>
        {
            var resourceName = $"AIService.Prompts.{name}.txt";
            using var stream = Assembly.GetManifestResourceStream(resourceName)
                ?? throw new FileNotFoundException($"Embedded prompt not found: {resourceName}");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        });
    }
}
