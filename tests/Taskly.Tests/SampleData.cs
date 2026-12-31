using Taskly.Models;
using Taskly.ViewModels;

internal static class SampleData
{
    public static T Add<T>(DocumentViewModel vm, string text, Category? category = null) where T : DocumentEntry
    {
        var draft = (T)vm.BeginDraft(category);
        vm.Finish(draft, text);
        return draft;
    }

    public static void Populate(DocumentViewModel vm)
    {
        var youtube = Add<Category>(vm, "YouTube");
        Add<TaskItem>(vm, "Crown Insider — Share the updated Sandringham analytics once YouTube Studio finishes processing the data.", youtube);
        Add<TaskItem>(vm, "Professor Lee — Test the two sibling-distance titles with their matching thumbnails.", youtube);
        Add<TaskItem>(vm, "Echoes of Betrayal — Finish and upload “House Deed Betrayal” with Margaret telling the story in first person.", youtube);
        var launch = Add<Category>(vm, "SoloToolkit launch decisions");
        Add<TaskItem>(vm, "Confirm the domain and a working contact channel.", launch);
        Add<TaskItem>(vm, "Review the policy and editorial content for approval.", launch);
        Add<TaskItem>(vm, "Decide on the remaining page designs.", launch);
    }
}
