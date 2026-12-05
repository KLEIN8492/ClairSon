using System;
static class TestMain
{
    static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        int f = ClairSon.SelfTest.RunAll(Console.WriteLine, false);
        return f == 0 ? 0 : 1;
    }
}
