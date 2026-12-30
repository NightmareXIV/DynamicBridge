namespace DynamicBridge.IPC.Glamourer;

public class GlamourerCommands
{
    public bool ApplyByGuid(Guid guid) => Svc.Commands.ProcessCommand($"/glamour apply {guid}|<me>");

    public bool Revert() => Svc.Commands.ProcessCommand("/glamour revert <me>");

    public bool RevertToAutomation() => Svc.Commands.ProcessCommand("/glamour reapplyautomation <me>");
}
