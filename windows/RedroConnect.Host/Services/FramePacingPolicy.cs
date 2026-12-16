namespace RedroConnect.Host.Services;

public static class FramePacingPolicy
{
    public static TimeSpan GetDelay(TimeSpan frameDuration, int frameBytes)
    {
        if (frameDuration < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(frameDuration));
        if (frameBytes < 0)
            throw new ArgumentOutOfRangeException(nameof(frameBytes));

        var targetInterval = frameDuration > TimeSpan.FromMilliseconds(350) || frameBytes > 700 * 1024
            ? TimeSpan.FromMilliseconds(500)
            : frameDuration > TimeSpan.FromMilliseconds(150) || frameBytes > 350 * 1024
                ? TimeSpan.FromMilliseconds(333)
                : TimeSpan.FromMilliseconds(200);

        var remaining = targetInterval - frameDuration;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }
}
