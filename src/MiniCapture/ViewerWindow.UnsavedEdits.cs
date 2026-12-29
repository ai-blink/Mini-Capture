using System.Windows;
using System.Windows.Threading;
using MiniCapture.Resources;

namespace MiniCapture;

internal enum UnsavedEditChoice
{
    Save,
    Discard,
    KeepEditing
}

internal enum HiddenAnnotationChoice
{
    ShowAndSave,
    SaveWithoutThem,
    Cancel
}

// Edits live only in memory until they are saved. Every way of leaving the edited image (another file, refresh, a new
// capture opened from outside, closing the window, quitting the app) goes through here first.
public partial class ViewerWindow
{
    private bool _unsavedPromptOpen;
    private bool _closeConfirmed;
    private CaptureImageFile? _switchTarget;

    // Replaced by tests, which must not open windows.
    internal Func<UnsavedEditChoice> AskUnsavedEdits { get; set; }

    internal Func<HiddenAnnotationChoice> AskHiddenAnnotations { get; set; }

    internal bool HasUnsavedEdits => _editableImage is not null && (_isDirty || _pieceActive);

    /// <summary>Asks about unsaved edits before the window is closed or the app quits. False = the user wants to stay.</summary>
    public bool ConfirmClose()
    {
        if (_closeConfirmed)
        {
            return true;
        }

        if (HasUnsavedEdits && WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal; // the question belongs to this window and would stay hidden with it
        }

        _closeConfirmed = !_unsavedPromptOpen && ConfirmLeaveEdits();
        return _closeConfirmed;
    }

    /// <summary>
    /// Decides whether <paramref name="file"/> may replace the edited image. Reloading the same file keeps the edits
    /// without a question (a refresh is about the list, not about the picture).
    /// </summary>
    private async Task<bool> ConfirmImageSwitchAsync(CaptureImageFile? file)
    {
        if (file is not null && PathsEqual(file.Path, _currentFile?.Path))
        {
            SelectInLists(file.Path);
            return false;
        }

        _switchTarget = file;
        if (_unsavedPromptOpen)
        {
            return false; // the open question decides for the newest target
        }

        _unsavedPromptOpen = true;
        try
        {
            await Dispatcher.Yield(DispatcherPriority.Input); // let the list finish the click that got us here
            var leave = ConfirmLeaveEdits();
            SelectInLists(leave ? _switchTarget?.Path : _currentFile?.Path);
            return leave;
        }
        finally
        {
            _unsavedPromptOpen = false;
        }
    }

    private bool ConfirmLeaveEdits() =>
        !HasUnsavedEdits || AskUnsavedEdits() switch
        {
            UnsavedEditChoice.Save => TrySaveCurrentImage(),
            UnsavedEditChoice.Discard => true,
            _ => false
        };

    private void SelectInLists(string? path)
    {
        _isLoadingSelection = true;
        _isSelectingDateRow = true;
        _isSelectingSearchRow = true;
        try
        {
            FileList.SelectedItem = FindFile(path);
            DateList.SelectedItem = _dateRows.FirstOrDefault(row => PathsEqual(row.File?.Path, path));
            SearchList.SelectedItem = _searchResults.FirstOrDefault(result => PathsEqual(result.Path, path));
        }
        finally
        {
            _isLoadingSelection = false;
            _isSelectingDateRow = false;
            _isSelectingSearchRow = false;
        }

        UpdateNavigationButtons();
    }

    private UnsavedEditChoice ShowUnsavedEditsDialog() =>
        ChoiceDialog.Ask(
            this,
            Strings.Unsaved_Title,
            string.Format(Strings.Unsaved_Message, _currentFile?.FileName),
            Strings.Unsaved_Save,
            Strings.Unsaved_Discard,
            Strings.Unsaved_KeepEditing) switch
        {
            0 => UnsavedEditChoice.Save,
            1 => UnsavedEditChoice.Discard,
            _ => UnsavedEditChoice.KeepEditing
        };

    // Hidden annotations are left out of the saved picture; a hidden mosaic would silently uncover what it covered.
    private bool ConfirmHiddenAnnotationsBeforeSave()
    {
        if (!_annotationsHidden || _annotations.Count == 0)
        {
            return true;
        }

        switch (AskHiddenAnnotations())
        {
            case HiddenAnnotationChoice.ShowAndSave:
                _annotationsHidden = false;
                RefreshLayers();
                return true;
            case HiddenAnnotationChoice.SaveWithoutThem:
                return true;
            default:
                return false;
        }
    }

    private HiddenAnnotationChoice ShowHiddenAnnotationsDialog() =>
        ChoiceDialog.Ask(
            this,
            Strings.HiddenSave_Title,
            Strings.HiddenSave_Message,
            Strings.HiddenSave_ShowAndSave,
            Strings.HiddenSave_SaveWithout,
            Strings.Common_Cancel) switch
        {
            0 => HiddenAnnotationChoice.ShowAndSave,
            1 => HiddenAnnotationChoice.SaveWithoutThem,
            _ => HiddenAnnotationChoice.Cancel
        };
}
