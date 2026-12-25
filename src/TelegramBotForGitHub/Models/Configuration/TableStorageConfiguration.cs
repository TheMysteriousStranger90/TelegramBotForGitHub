using System.ComponentModel.DataAnnotations;

namespace TelegramBotForGitHub.Models.Configuration;

public sealed class TableStorageConfiguration
{
    public const string SectionName = "TableStorage";

    [Required]
    public string ConnectionString { get; set; } = string.Empty;

    [Required]
    public string TableName { get; set; } = "TelegramBotData";
}
