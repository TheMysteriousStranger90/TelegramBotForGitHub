using Newtonsoft.Json;

namespace TelegramBotForGitHub.Models;

public class GitHubPushEvent
{
    [JsonProperty("ref")]
    public string? Ref { get; set; }
    
    [JsonProperty("before")]
    public string? Before { get; set; }
    
    [JsonProperty("after")]
    public string? After { get; set; }
    
    [JsonProperty("created")]
    public bool Created { get; set; }

    [JsonProperty("deleted")]
    public bool Deleted { get; set; }

    [JsonProperty("compare")]
    public string? Compare { get; set; }

    [JsonProperty("repository")]
    public GitHubRepository? Repository { get; set; }
    
    [JsonProperty("pusher")]
    public GitHubUserProfile? Pusher { get; set; }
    
    [JsonProperty("sender")]
    public GitHubUserProfile? Sender { get; set; }

    [JsonProperty("commits")]
    public List<GitHubCommit>? Commits { get; set; }
}