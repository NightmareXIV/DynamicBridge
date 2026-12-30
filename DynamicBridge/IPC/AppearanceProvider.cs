using System.Threading;

namespace DynamicBridge.IPC;

public class AppearanceProvider(string name, int major, Func<(int Major, int Minor)> version)
{
    private int Change = 1;
    private long ProbeAt;
    private int ProbeAttempts;
    private int ListFailures;
    public bool Ready { get; private set; }
    public string Status { get; private set; } = "Unavailable";
    public string Error { get; private set; }
    public bool Pending { get; private set; }
    private long RetryAt;
    private int Attempts;
    public bool CanRun => Pending && Ready && Volatile.Read(ref Change) == 0 && Environment.TickCount64 >= RetryAt;

    public void Initialized() => Interlocked.Exchange(ref Change, 1);
    public void Disposed() => Interlocked.Exchange(ref Change, -1);

    public bool Update()
    {
        var change = Interlocked.Exchange(ref Change, 0);
        if(change == 0 && (ProbeAt == 0 || Environment.TickCount64 < ProbeAt))
        {
            return false;
        }

        if(change != 0)
        {
            ProbeAttempts = 0;
            ListFailures = 0;
        }
        Ready = false;
        Status = "Unavailable";
        ProbeAt = 0;
        if(change >= 0)
        {
            try
            {
                var api = version();
                Ready = api.Major == major;
                Status = $"API {api.Major}.{api.Minor}" + (Ready ? "" : " (unsupported)");
            }
            catch(Exception e)
            {
                if(++ProbeAttempts < 4)
                {
                    ProbeAt = Environment.TickCount64 + 2000;
                }
                if(ProbeAttempts == 1)
                {
                    PluginLog.Debug($"{name} IPC unavailable. {e.Message}");
                }
            }
        }
        return true;
    }

    public void Start(bool pending)
    {
        Error = null;
        Pending = pending;
        Attempts = 0;
        RetryAt = 0;
    }

    public void Complete()
    {
        Pending = false;
        Error = null;
    }

    public void ListLoaded() => ListFailures = 0;

    public void Refresh()
    {
        if(!Ready && ProbeAt == 0 && (ListFailures > 0 || ProbeAttempts > 0))
        {
            Initialized();
        }
    }

    public void Fail(string message, bool retry = true)
    {
        if(Error != message)
        {
            PluginLog.Warning($"{name} - {message}");
            Error = message;
        }
        if(retry && ++Attempts <= 3)
        {
            RetryAt = Environment.TickCount64 + 500 * Attempts;
        }
        else
        {
            Pending = false;
        }
    }

    public void ListFailed(Exception e)
    {
        Ready = false;
        Status = "List unavailable";
        Error = e.Message;
        if(++ListFailures == 1)
        {
            PluginLog.Warning($"{name} list unavailable. {e.Message}");
        }
        if(ListFailures <= 3)
        {
            ProbeAt = Environment.TickCount64 + 2000;
        }
    }
}
