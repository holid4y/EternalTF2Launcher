using Eternal.Core.Mods;

namespace Eternal.App.ViewModels;

public sealed partial class MainViewModel
{
    public async Task<bool> ConfirmAsync(string title, string message, string confirm = "OK", string cancel = "Cancel", bool danger = false)
    {
        var dialog = new DialogViewModel { Title = title, Message = message, ConfirmText = confirm, CancelText = cancel, Danger = danger };
        Dialog = dialog;
        try
        {
            return await dialog.Result;
        }
        finally
        {
            if (Dialog == dialog)
                Dialog = null;
        }
    }

    public async Task AlertAsync(string title, string message)
    {
        var dialog = new DialogViewModel { Title = title, Message = message };
        Dialog = dialog;
        await dialog.Result;
        if (Dialog == dialog)
            Dialog = null;
    }

    public async Task<IReadOnlyList<string>?> ChoosePartsAsync(ImportPlan plan)
    {
        var choice = new ImportChoiceViewModel(plan);
        ImportChoice = choice;
        try
        {
            return await choice.Result;
        }
        finally
        {
            if (ImportChoice == choice)
                ImportChoice = null;
        }
    }

    public async Task<string?> PromptAsync(string title, string message, string initial = "", string confirm = "Save", bool secret = false)
    {
        var dialog = new DialogViewModel { Title = title, Message = message, ConfirmText = confirm, CancelText = "Cancel", HasInput = true, Input = initial, Secret = secret };
        Dialog = dialog;
        try
        {
            return await dialog.Result ? (secret ? dialog.Input : dialog.Input.Trim()) : null;
        }
        finally
        {
            if (Dialog == dialog)
                Dialog = null;
        }
    }
}
