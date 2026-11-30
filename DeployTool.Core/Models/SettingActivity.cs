namespace DeployTool.Core.Models;

/// <summary>
/// What a long-running setting is doing right now, for the "Installeren" screen
/// (e.g. "Update 5 van 5 downloaden · 1,2 van 2,8 GB" at 43%). Not logged: the setting logs itself.
/// </summary>
/// <param name="Text">Main line, e.g. what is happening and how much.</param>
/// <param name="SubText">Second line, e.g. the update's title.</param>
/// <param name="Percent">0–100, or null when there is no meaningful percentage.</param>
public sealed record SettingActivity(string Text, string? SubText = null, double? Percent = null);
