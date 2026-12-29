namespace Tinapayan.Shared.Presentation.Screens;

/// <summary>A record view as its page works it (RecordViewState): its tabs, its load, and the record its address names.</summary>
public interface IRecordView<TForm> : IRecordOpener
    where TForm : ScreenState, ITabForm, IDisposable
{
    RecordTabs<TForm> Tabs { get; }

    ScreenCommand LoadCommand { get; }

    /// <summary>An address is waiting for the view's load to open its record: what the view's address says meanwhile stays.</summary>
    bool IsOpeningRecord { get; }

    /// <summary>The view's address names no saved record now: one still waiting for the load to open it no longer is.</summary>
    void StopOpeningRecord();

    void ShowNumbered(int number);

    Task<bool> CloseTabAsync(RecordTab<TForm> tab);
}
