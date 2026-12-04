// ********************************************
//  ClassName：       ChatHistoryStore.cs
//  CreateTime：      2026-12-02  15:22
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  15:26
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Text.Json;
using StockLab.Core.Models;

namespace StockLab.Core.Storage;

/// <summary>
/// AI 对话历史：存在配置目录下的 <c>chat-history.json</c>，
/// 只保留最近若干条会话，文件损坏时自动丢弃而不是让程序起不来。
/// </summary>
public sealed class ChatHistoryStore
{
    private const int MaxSessions = 30;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _filePath;

    public ChatHistoryStore(string directory)
    {
        Directory = directory;
        _filePath = Path.Combine(directory, "chat-history.json");
    }

    /// <summary>存储目录。</summary>
    public string Directory { get; }

    /// <summary>文件路径。</summary>
    public string FilePath => _filePath;

    /// <summary>读取全部会话（按更新时间倒序）。</summary>
    public List<AiChatSession> Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new List<AiChatSession>();
            }

            var json = File.ReadAllText(_filePath);
            var list = JsonSerializer.Deserialize<List<AiChatSession>>(json, Options) ?? new List<AiChatSession>();
            return list.OrderByDescending(s => s.UpdatedAt).ToList();
        }
        catch (Exception)
        {
            return new List<AiChatSession>();
        }
    }

    /// <summary>保存全部会话（自动截断到最近 30 条）。</summary>
    public bool Save(IEnumerable<AiChatSession> sessions)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);

            var list = sessions
                .Where(s => s.Messages.Count > 0)
                .OrderByDescending(s => s.UpdatedAt)
                .Take(MaxSessions)
                .ToList();

            var json = JsonSerializer.Serialize(list, Options);
            var temp = _filePath + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, _filePath, overwrite: true);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
