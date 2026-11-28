using System.Collections.Generic;

namespace ViceLauncher.Model;

public enum FlagKind
{
    Switch,
    Value,
    Env
}

public sealed class FlagOption
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string Desc { get; set; } = "";
    public FlagKind Kind { get; set; }
    public string? Default { get; set; }
    public bool IsChecked { get; set; }
    public string? Value { get; set; }
    public string Section { get; set; } = "Options";
}

public sealed class SourceSpec
{
    public string Type { get; set; } = "git";
    public string Asset { get; set; } = "*";
    public string Dest { get; set; } = "app";
}

public sealed class PrepSpec
{
    public string Type { get; set; } = "none";
    public string Args { get; set; } = "";
}

public sealed class RunSpec
{
    public string Exe { get; set; } = "";
    public string Args { get; set; } = "";
    public string WorkingDir { get; set; } = "";

    /// <summary>Answer sent to a first-run prompt on stdin. Empty closes stdin, which most tools read as "no".</summary>
    public string Stdin { get; set; } = "";
}

public sealed class Recipe
{
    public string Id { get; set; } = "";
    public string Repo { get; set; } = "";
    public string Branch { get; set; } = "main";
    public string Readme { get; set; } = "README.md";
    public SourceSpec Source { get; set; } = new();
    public PrepSpec Prep { get; set; } = new();
    public RunSpec Run { get; set; } = new();
    public List<FlagOption> Flags { get; set; } = new();
    public List<string> Writable { get; set; } = new();
    public string Notes { get; set; } = "";
}
