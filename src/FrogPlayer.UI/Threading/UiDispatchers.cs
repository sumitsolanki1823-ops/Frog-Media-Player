namespace FrogPlayer.UI.ViewModels;

public interface IUiDispatcher
{
    void Invoke(Action action);
}

public sealed class ImmediateUiDispatcher : IUiDispatcher
{
    public void Invoke(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        action();
    }
}
