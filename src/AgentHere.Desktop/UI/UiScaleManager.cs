using System.Windows.Media;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.UI;

internal sealed class UiScaleManager
{
    public double Scale { get; private set; } = 1d;

    public event Action<double>? ScaleChanged;

    public void Apply(int percent)
    {
        var scale = UiScaleLevels.GetScale(percent);
        if (Math.Abs(scale - Scale) < 0.001)
        {
            return;
        }

        Scale = scale;
        ScaleChanged?.Invoke(scale);
    }

    public static Transform CreateTransform(double scale)
    {
        if (Math.Abs(scale - 1d) < 0.001)
        {
            return Transform.Identity;
        }

        var transform = new ScaleTransform(scale, scale);
        transform.Freeze();
        return transform;
    }
}
