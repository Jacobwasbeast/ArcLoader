using System;
using Arc;
using ConsolesForever.Util.Math;

namespace ArcSelfTest;

[Mixin(typeof(Mth))]
public static class MthMixin
{
    public static int HeadCalls;
    public static int ReturnCalls;
    public static int RedirectCalls;
    public static int InvokeCalls;
    public static int TailCalls;
    public static int OverwriteCalls;

    public static void Reset()
    {
        HeadCalls = ReturnCalls = RedirectCalls = InvokeCalls = TailCalls = OverwriteCalls = 0;
    }

    [Inject("AsbMax", At.Head)]
    public static void AsbMaxHead(double a, double b, ref CallbackInfo ci, ref double result)
    {
        ++HeadCalls;
        if (a == 12345.0)
        {
            result = 777.0;
            ci.Cancel();
        }
    }

    [Inject("AsbMax", At.Return)]
    public static void AsbMaxReturn(double a, double b, ref CallbackInfo ci, ref double result)
    {
        ++ReturnCalls;
    }

    [Redirect("FastInvSqrt", "System.BitConverter::DoubleToInt64Bits")]
    public static long FastInvSqrtBits(double value)
    {
        ++RedirectCalls;
        return BitConverter.DoubleToInt64Bits(value);
    }

    [Inject("FastInvSqrt", At.Invoke, Target = "System.BitConverter::Int64BitsToDouble")]
    public static void FastInvSqrtInvoke(double value, ref CallbackInfo ci, ref double result)
    {
        ++InvokeCalls;
    }

    [Inject("FastInvSqrt", At.Tail)]
    public static void FastInvSqrtTail(double value, ref CallbackInfo ci, ref double result)
    {
        ++TailCalls;
    }

    [Overwrite("ClampedLerp")]
    public static double ClampedLerp(double from, double to, double t)
    {
        ++OverwriteCalls;
        if (t < 0.0)
            return from;
        if (t > 1.0)
            return to;
        return (to - from) * t + from;
    }
}
