using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using LumineDesk.App.Services;
using LumineDesk.Core.Ports;
using LumineDesk.Core.Prompts;

namespace LumineDesk.App.ViewModels;

/// <summary>
/// 提示词页：编辑游戏正文（默认显示原版内置内容），保存为用户覆盖或恢复默认，新建游戏，预览最终 system prompt。
/// 有未保存的修改时不能切换游戏，避免误丢修改。
/// </summary>
public sealed partial class PromptsViewModel : ObservableObject
{
    /// <summary>提示词存储。</summary>
    private readonly IPromptRepository _prompts;

    /// <summary>设置（读取游戏的指令用于预览）。</summary>
    private readonly SettingsService _settings;

    /// <summary>消息（通知运行页刷新游戏列表）。</summary>
    private readonly IMessenger _messenger;

    /// <summary>正在载入文本，不标记为修改。</summary>
    private bool _loading;

    /// <summary>选中的游戏。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(RestoreDefaultCommand))]
    private string? _selectedGame;

    /// <summary>游戏正文。</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>是否有未保存的修改。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSwitchGame))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(DiscardCommand))]
    private bool _isDirty;

    /// <summary>当前生效的是否为用户覆盖。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreDefaultCommand))]
    private bool _isCustomized;

    /// <summary>是否为内置游戏（有默认内容）。</summary>
    [ObservableProperty]
    private bool _hasDefault;

    /// <summary>状态说明。</summary>
    [ObservableProperty]
    private string? _message;

    /// <summary>新建游戏的名称。</summary>
    [ObservableProperty]
    private string _newGameName = string.Empty;

    /// <summary>预览使用的模式。</summary>
    [ObservableProperty]
    private ModelMode _previewMode = ModelMode.Reasoning;

    /// <summary>预览的 reasoning_history_rounds（实际值由服务端报告）。</summary>
    [ObservableProperty]
    private int _previewHistoryRounds = 4;

    /// <summary>预览结果。</summary>
    [ObservableProperty]
    private string _previewText = string.Empty;

    /// <summary>创建提示词页。</summary>
    public PromptsViewModel(IPromptRepository prompts, SettingsService settings, IMessenger messenger)
    {
        _prompts = prompts;
        _settings = settings;
        _messenger = messenger;
        LoadGames(settings.Current.SelectedGame);
    }

    /// <summary>游戏列表。</summary>
    public ObservableCollection<string> Games { get; } = [];

    /// <summary>预览模式选项。</summary>
    public IReadOnlyList<Option<ModelMode>> ModelModes => DisplayNames.ModelModes;

    /// <summary>没有未保存的修改时才能切换游戏。</summary>
    public bool CanSwitchGame => !IsDirty;

    /// <summary>保存为用户覆盖。</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (!TryRun(() => _prompts.SaveGamePrompt(SelectedGame!, Text)))
        {
            return;
        }

        IsDirty = false;
        IsCustomized = true;
        Message = HasDefault ? "已保存，运行时使用修改后的内容" : "已保存";
        UpdatePreview();
    }

    /// <summary>是否可以保存。</summary>
    private bool CanSave() => SelectedGame is not null && IsDirty;

    /// <summary>放弃修改。</summary>
    [RelayCommand(CanExecute = nameof(IsDirty))]
    private void Discard() => Load(SelectedGame);

    /// <summary>删除用户覆盖；用户新建的游戏会被删除。</summary>
    [RelayCommand(CanExecute = nameof(CanRestoreDefault))]
    private void RestoreDefault()
    {
        var game = SelectedGame!;
        if (!TryRun(() => _prompts.RestoreDefault(game)))
        {
            return;
        }

        if (HasDefault)
        {
            Load(game);
            Message = "已恢复原版内容";
        }
        else
        {
            LoadGames(null);
            _messenger.Send(new GamesChangedMessage(null));
            Message = $"已删除 {game}";
        }
    }

    /// <summary>是否可以恢复默认。</summary>
    private bool CanRestoreDefault() => SelectedGame is not null && IsCustomized;

    /// <summary>新建游戏：以当前正文为起点。名称以 _en 结尾时使用英文的模式结尾（与原版相同）。</summary>
    [RelayCommand]
    private void NewGame()
    {
        var name = NewGameName.Trim();
        if (name.Length == 0)
        {
            Message = "请输入游戏名";
            return;
        }

        if (Games.Contains(name))
        {
            Message = $"{name} 已存在";
            return;
        }

        var template = Text.Length > 0 ? Text : "<instruction>";
        if (!TryRun(() => _prompts.SaveGamePrompt(name, template)))
        {
            return;
        }

        NewGameName = string.Empty;
        IsDirty = false;
        LoadGames(name);
        _messenger.Send(new GamesChangedMessage(name));
        Message = $"已新建 {name}（语言：{SystemPromptBuilder.Language(name)}）";
    }

    /// <summary>刷新预览。</summary>
    [RelayCommand]
    private void UpdatePreview()
    {
        if (SelectedGame is not { } game)
        {
            PreviewText = string.Empty;
            return;
        }

        try
        {
            var settings = _settings.Current;
            var instruction = settings.Games.TryGetValue(game, out var profile) && profile.Instruction is { } text
                ? text
                : settings.DefaultInstruction;
            var template = SystemPromptBuilder.Compose(Text, _prompts.GetModeEnding(PreviewMode, game));
            PreviewText = SystemPromptBuilder.Fill(template, instruction, PreviewHistoryRounds);
        }
        catch (Exception exception)
        {
            PreviewText = $"无法生成：{exception.Message}";
        }
    }

    /// <summary>切换游戏时载入正文。</summary>
    partial void OnSelectedGameChanged(string? value) => Load(value);

    /// <summary>正文修改时标记为未保存。</summary>
    partial void OnTextChanged(string value)
    {
        if (!_loading)
        {
            IsDirty = true;
        }
    }

    /// <summary>预览模式变化时刷新。</summary>
    partial void OnPreviewModeChanged(ModelMode value) => UpdatePreview();

    /// <summary>预览轮数变化时刷新。</summary>
    partial void OnPreviewHistoryRoundsChanged(int value) => UpdatePreview();

    /// <summary>载入游戏列表并选中指定游戏。</summary>
    private void LoadGames(string? select)
    {
        Games.Clear();
        foreach (var game in _prompts.ListGames())
        {
            Games.Add(game);
        }

        var target = select is not null && Games.Contains(select) ? select : Games.FirstOrDefault();
        if (target == SelectedGame)
        {
            Load(target);
        }
        else
        {
            SelectedGame = target;
        }
    }

    /// <summary>载入正文和状态。</summary>
    private void Load(string? game)
    {
        _loading = true;
        try
        {
            Text = game is null ? string.Empty : _prompts.GetGamePrompt(game);
            IsCustomized = game is not null && _prompts.IsCustomized(game);
            HasDefault = game is not null && _prompts.GetDefaultGamePrompt(game) is not null;
            IsDirty = false;
            Message = game is null ? null : IsCustomized ? "当前使用修改后的内容" : "当前使用原版内容";
        }
        catch (Exception exception)
        {
            Text = string.Empty;
            Message = exception.Message;
        }
        finally
        {
            _loading = false;
        }

        UpdatePreview();
    }

    /// <summary>执行存储操作，失败时显示原因。</summary>
    private bool TryRun(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception exception)
        {
            Message = exception.Message;
            return false;
        }
    }
}
