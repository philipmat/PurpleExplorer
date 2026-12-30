namespace PurpleExplorer.Models;

/// <summary>A null maximum requests all messages.</summary>
public readonly record struct MessageFetchOptions(int? MaxCount, MessageFetchOrder Order);
