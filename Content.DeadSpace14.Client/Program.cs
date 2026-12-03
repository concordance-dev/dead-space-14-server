// SPDX-License-Identifier: MPL-2.0

using Robust.Client;

namespace Content.DeadSpace14.Client;

internal sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        ContentStart.Start(args);
    }
}
