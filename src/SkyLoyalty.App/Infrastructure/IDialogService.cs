namespace SkyLoyalty.App.Infrastructure;

public interface IDialogService
{
    void Info(string title, string message);
    void Error(string title, string message);
    bool Confirm(string title, string message);
    string? PromptPin(string title);
    string? PromptText(string title, string prompt);
}
