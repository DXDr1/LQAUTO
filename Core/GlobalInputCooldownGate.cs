using System;
using System.Threading;
using System.Threading.Tasks;

namespace LQAUTO.Core;

public static class GlobalInputCooldownGate
{
    public static async Task WaitAsync(CancellationToken token)
    {
        while (CanhBaoCooldownVisualState.TryGetFresh(out _, out double remainingSeconds, out _))
        {
            token.ThrowIfCancellationRequested();
            int delayMs = Math.Clamp((int)Math.Ceiling(remainingSeconds * 1000.0), 1, 250);
            await Task.Delay(delayMs, token);
        }
    }
}
