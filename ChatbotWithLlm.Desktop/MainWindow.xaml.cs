using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using ChatbotWithLlm.Core;
using System.Net.Http;

namespace ChatbotWithLlm.Desktop;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    public MainWindowViewModel ViewModel { get; }

    public MainWindow()
    {
        InitializeComponent();

        // Basit, manuel bağımlılık oluşturma
        var apiKey = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY") ?? string.Empty;
        var options = new LlmApiOptions
        {
            ApiKey = apiKey,
            // Ücretsiz model: meta-llama/llama-3.2-3b-instruct:free
            // Ücretli ama ucuz: openai/gpt-4o-mini
            Model = "meta-llama/llama-3.2-3b-instruct:free",
            MaxTokens = 1024,
            Temperature = 0.7
        };
        
        // HttpClient'ı static olarak paylaş (performans için)
        var httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(60) // 60 saniye timeout
        };
        var llmClient = new OpenRouterLlmClient(httpClient, options);
        var chatService = new ChatService(llmClient);

        ViewModel = new MainWindowViewModel(chatService);
        DataContext = ViewModel;

        // Mesaj eklendiğinde scroll yap
        ViewModel.Messages.CollectionChanged += (s, e) =>
        {
            if (e.NewItems != null && e.NewItems.Count > 0)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    MessageScrollViewer.ScrollToEnd();
                }), System.Windows.Threading.DispatcherPriority.Background);
            }
        };
    }

    private void InputTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (ViewModel.SendCommand.CanExecute(null))
            {
                ViewModel.SendCommand.Execute(null);
                e.Handled = true;
            }
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private string _inputText = string.Empty;
    private bool _isBusy;
    private string _statusMessage = "Hazır";

    public event PropertyChangedEventHandler? PropertyChanged;

    public System.Collections.ObjectModel.ObservableCollection<ChatMessageViewModel> Messages { get; } =
        new System.Collections.ObjectModel.ObservableCollection<ChatMessageViewModel>();

    private readonly IChatService _chatService;

    public string InputText
    {
        get => _inputText;
        set
        {
            if (_inputText != value)
            {
                _inputText = value;
                OnPropertyChanged();
                (SendCommand as RelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (_isBusy != value)
            {
                _isBusy = value;
                OnPropertyChanged();
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set
        {
            if (_statusMessage != value)
            {
                _statusMessage = value;
                OnPropertyChanged();
            }
        }
    }

    public ICommand SendCommand { get; }

    public MainWindowViewModel(IChatService chatService)
    {
        _chatService = chatService;
        SendCommand = new RelayCommand(async _ => await SendAsync(), _ => !IsBusy && !string.IsNullOrWhiteSpace(InputText));
    }

    private async System.Threading.Tasks.Task SendAsync()
    {
        var text = InputText.Trim();
        if (string.IsNullOrEmpty(text))
            return;

        try
        {
            IsBusy = true;
            StatusMessage = "Mesaj gönderiliyor...";
            (SendCommand as RelayCommand)?.RaiseCanExecuteChanged();

            var history = new List<ChatMessage>();
            foreach (var m in Messages)
            {
                var role = m.Role == "user" ? ChatRole.User : ChatRole.Assistant;
                history.Add(new ChatMessage(role, m.Content));
            }

            Messages.Add(new ChatMessageViewModel("user", text));
            InputText = string.Empty;

            StatusMessage = "LLM düşünüyor...";
            var response = await _chatService.SendAsync(history, text);
            Messages.Add(new ChatMessageViewModel("assistant", response.Content));

            StatusMessage = "Hazır";
        }
        catch (Exception ex)
        {
            var errorMsg = ex.Message;
            if (errorMsg.Contains("API anahtarı") || errorMsg.Contains("OPENROUTER_API_KEY"))
            {
                errorMsg = "API anahtarı bulunamadı. Lütfen OPENROUTER_API_KEY ortam değişkenini ayarlayın.";
            }
            else if (errorMsg.Contains("401") || errorMsg.Contains("Unauthorized"))
            {
                errorMsg = "API anahtarı geçersiz. Lütfen doğru API anahtarını kontrol edin.";
            }
            else if (errorMsg.Contains("429") || errorMsg.Contains("rate limit"))
            {
                errorMsg = "Çok fazla istek gönderildi. Lütfen birkaç saniye bekleyin.";
            }
            else if (errorMsg.Contains("timeout") || errorMsg.Contains("Timeout"))
            {
                errorMsg = "İstek zaman aşımına uğradı. Lütfen tekrar deneyin.";
            }

            StatusMessage = $"Hata: {errorMsg}";
            Messages.Add(new ChatMessageViewModel("assistant", $"❌ Hata: {errorMsg}"));

            MessageBox.Show(
                $"Mesaj gönderilirken bir hata oluştu:\n\n{errorMsg}",
                "Hata",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            IsBusy = false;
            (SendCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }
    }


    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public sealed class ChatMessageViewModel
{
    public string Role { get; }
    public string Content { get; }

    public ChatMessageViewModel(string role, string content)
    {
        Role = role;
        Content = content;
    }
}

public sealed class RelayCommand : ICommand
{
    private readonly System.Action<object?> _execute;
    private readonly System.Func<object?, bool>? _canExecute;

    public RelayCommand(System.Action<object?> execute, System.Func<object?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

    public void Execute(object? parameter) => _execute(parameter);

    public event System.EventHandler? CanExecuteChanged;

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, System.EventArgs.Empty);
}