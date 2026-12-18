namespace ClipMcp.Service;

/// <summary>Turns the login autostart on and off; an interface so tests do not touch the real system.</summary>
public interface IAutostartSwitch
{
    bool IsEnabled { get; }

    void Set(bool enabled);
}

/// <summary>The real autostart entry of this user (see <see cref="Autostart"/>).</summary>
public sealed class SystemAutostartSwitch : IAutostartSwitch
{
    public bool IsEnabled => Autostart.IsEnabled();

    public void Set(bool enabled)
    {
        if (enabled == IsEnabled)
        {
            return;
        }

        if (enabled)
        {
            Autostart.Enable();
        }
        else
        {
            Autostart.Disable();
        }
    }
}
