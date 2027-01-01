using System;
using System.IO;
using Xunit;

namespace Goose2Client.Tests;

public class ShadowOptionsSceneTests
{
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "project.godot")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not find project.godot");
    }

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepositoryRoot(), relative));

    private static string OptionsScene() => Read("Scenes/UI/OptionsWindow.tscn");

    private static string NodeBlock(string scene, string name)
    {
        int start = scene.IndexOf($"[node name=\"{name}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, $"node '{name}' not found");
        int end = scene.IndexOf("[node name=", start + 1, StringComparison.Ordinal);
        return scene.Substring(start, end < 0 ? scene.Length - start : end - start);
    }

    private static string MethodBody(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"signature not found: {signature}");
        int brace = source.IndexOf('{', start);
        Assert.True(brace > start, $"no brace after signature: {signature}");
        int depth = 0;
        for (int i = brace; i < source.Length; i++)
        {
            if (source[i] == '{')
                depth++;
            else if (source[i] == '}' && --depth == 0)
                return source.Substring(start, i - start + 1);
        }
        throw new InvalidOperationException($"unbalanced braces after: {signature}");
    }

    [Theory]
    [InlineData("CharacterShadows", "Character shadows")]
    [InlineData("MapShadows", "Map shadows")]
    public void Shadow_option_is_in_the_display_tab_saved_and_applied(string option, string label)
    {
        var check = NodeBlock(OptionsScene(), option + "Check");
        Assert.Contains("type=\"CheckBox\"", check);
        Assert.Contains("parent=\"Content/Tabs/Display\"", check);
        Assert.Contains($"text = \"{label}\"", check);

        var window = Read("Scripts/UI/OptionsWindow.cs");
        Assert.Contains($"GetOption<bool>(Options.{option}, true)", window);
        var body = MethodBody(window, $"private void On{option}Changed(bool pressed)");
        Assert.Contains($"cs.Options[Options.{option}] = pressed", body);
        Assert.Contains("cs.Save();", body);
        Assert.Contains($"GameManager.Instance.{option} = pressed", body);
        Assert.Contains($"{option} = CharacterSettings.GetOption<bool>(Options.{option}, true);", Read("Scripts/GameManager.cs"));
    }
}
