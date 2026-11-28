using Berwick.Core;
using Berwick.Workshop;
using System.Reflection;
using System.Windows.Controls;

internal static class IsoPatchWindowTests
{
    public static void Run(Action<string, Action> test)
    {
        test("Project patch planning reports validation and recovers when corrected", () => OnSta(() =>
        {
            bool bad = true;
            string message = "Shield conflicts with Parry at 0x1234";
            string source = Path.GetTempFileName();
            try
            {
                var window = new IsoPatchesWindow(() => bad
                    ? throw new EditException(message)
                    : new PatchProject(source, "sha", [], "Example", "Japanese", 1));
                try
                {
                    var estimate = Field<TextBlock>(window, "makeEstimate");
                    var fromProject = Field<RadioButton>(window, "fromProject");
                    if (!estimate.Text.Contains("Shield conflicts with Parry at 0x1234") || !fromProject.IsEnabled)
                        throw new Exception("Planning failure was hidden or project mode disabled");
                    string output = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xdelta");
                    var pathRow = Field<object>(window, "makeOutput");
                    Field<TextBox>(pathRow, "box").Text = output;
                    typeof(IsoPatchesWindow).GetMethod("Make", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
                    if (!Field<TextBlock>(window, "result").Text.Contains("Shield conflicts with Parry at 0x1234") || File.Exists(output))
                        throw new Exception("Rejected plan lost its diagnostic or created output");
                    message = "Another invalid rule";
                    typeof(IsoPatchesWindow).GetMethod("UpdateMake", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
                    if (!Field<TextBlock>(window, "result").Text.Contains(message))
                        throw new Exception("An earlier planning failure remained after the error changed");
                    bad = false;
                    typeof(IsoPatchesWindow).GetMethod("UpdateMake", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
                    if (estimate.Text.Contains("Shield conflicts") || Field<TextBlock>(window, "result").Text.Contains("Shield conflicts") || !fromProject.IsEnabled)
                        throw new Exception("Corrected project retained stale error state");
                }
                finally { window.Close(); }
            }
            finally { File.Delete(source); }
        }));
        test("Missing project is distinct from an invalid plan", () => OnSta(() =>
        {
            var window = new IsoPatchesWindow(() => null);
            try
            {
                if (Field<RadioButton>(window, "fromProject").IsEnabled || Field<RadioButton>(window, "fromImages").IsChecked != true)
                    throw new Exception("Missing project did not select the image workflow");
            }
            finally { window.Close(); }
        }));
    }

    private static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;
    private static void OnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception e) { failure = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start(); thread.Join();
        if (failure is not null) throw failure;
    }
}
