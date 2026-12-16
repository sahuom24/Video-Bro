using CommunityToolkit.Mvvm.Messaging.Messages;

namespace Screenbox.Core.Messages;

public sealed class ChangeSubtitleDelayRequestMessage : RequestMessage<double>
{
    public double Value { get; }
    public bool IsOffset { get; }

    public ChangeSubtitleDelayRequestMessage(double value, bool isOffset = false)
    {
        Value = value;
        IsOffset = isOffset;
    }
}
