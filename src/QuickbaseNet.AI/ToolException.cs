namespace QuickbaseNet.AI;

/// <summary>A problem with the model's arguments. The message goes back to the model so it can correct the call.</summary>
internal sealed class ToolException(string message) : Exception(message);
