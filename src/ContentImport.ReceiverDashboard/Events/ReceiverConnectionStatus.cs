namespace ContentImport.ReceiverDashboard.Events;

public static class ReceiverConnectionStatus
{
    public const string Starting = "Starting";
    public const string Disabled = "Disabled";
    public const string WaitingForKafka = "WaitingForKafka";
    public const string Connecting = "Connecting";
    public const string Connected = "Connected";
    public const string Reconnecting = "Reconnecting";
    public const string Stopped = "Stopped";
    public const string Error = "Error";
}
