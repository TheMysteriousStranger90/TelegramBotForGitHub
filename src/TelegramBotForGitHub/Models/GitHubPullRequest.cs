using Newtonsoft.Json;

namespace TelegramBotForGitHub.Models;

public class GitHubPullRequest
{
    [JsonProperty("id")]
    public long Id { get; set; }
    
    [JsonProperty("number")]
    public int Number { get; set; }
    
    [JsonProperty("title")]
    public string? Title { get; set; }
    
    [JsonProperty("body")]
    public string? Body { get; set; }
    
    [JsonProperty("state")]
    public string? State { get; set; }
    
    [JsonProperty("merged")]
    public bool? Merged { get; set; }

    [JsonProperty("html_url")]
    public string? HtmlUrl { get; set; }
    
    [JsonProperty("user")]
    public GitHubUserProfile? User { get; set; }
    
    [JsonProperty("head")]
    public GitHubPullRequestBranch? Head { get; set; }
    
    [JsonProperty("base")]
    public GitHubPullRequestBranch? Base { get; set; }
}