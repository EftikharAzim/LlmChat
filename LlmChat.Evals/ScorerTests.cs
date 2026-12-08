using LlmChat.Core;
using LlmChat.Rag;
using Microsoft.Extensions.AI;
using Xunit;
using Xunit.Abstractions;

namespace LlmChat.Evals;

[Collection("rag")]
public sealed class ScorerTests
{
    // Quality gates. Tune as the corpus/model evolves.
    private const double RetrievalRecallGate = 0.80;
    private const double AnswerAccuracyGate = 0.75;
    private const double RefusalAccuracyGate = 1.00;
    private const double FaithfulnessGate = 0.80;

    private readonly RagEvalFixture _fx;
    private readonly ITestOutputHelper _out;

    public ScorerTests(RagEvalFixture fx, ITestOutputHelper output) => (_fx, _out) = (fx, output);

    private bool Skip()
    {
        if (_fx.Enabled) return false;
        _out.WriteLine("SKIPPED: set GEMINI_API_KEY to run live RAG evals.");
        return true;
    }

    [Fact]
    public async Task Retrieval_recall_at_k_meets_gate()
    {
        if (Skip()) return;

        var inCorpus = EvalData.Cases.Where(c => c.InCorpus).ToList();
        var hits = 0;

        foreach (var c in inCorpus)
        {
            var embedded = await _fx.Embeddings.GenerateAsync(new[] { c.Question });
            var results = await _fx.Store.SearchAsync(embedded[0].Vector, topK: 5);
            var found = results.Any(r => r.Chunk.Source == c.ExpectedSource);
            if (found) hits++;
            _out.WriteLine($"[recall] {(found ? "HIT " : "MISS")} {c.Question} -> expected {c.ExpectedSource}");
        }

        var recall = (double)hits / inCorpus.Count;
        _out.WriteLine($"retrieval recall@5 = {recall:P0} ({hits}/{inCorpus.Count})");
        Assert.True(recall >= RetrievalRecallGate, $"recall@5 {recall:P0} < gate {RetrievalRecallGate:P0}");
    }

    [Fact]
    public async Task Answer_accuracy_meets_gate()
    {
        if (Skip()) return;

        var inCorpus = EvalData.Cases.Where(c => c.InCorpus).ToList();
        var correct = 0;

        foreach (var c in inCorpus)
        {
            var ans = await _fx.Rag.AskAsync(c.Question);
            var ok = ans.Grounded &&
                     c.ExpectedAnswerContains.All(k => ans.Text.Contains(k, StringComparison.OrdinalIgnoreCase));
            if (ok) correct++;
            _out.WriteLine($"[answer] {(ok ? "OK  " : "BAD ")} {c.Question} -> {ans.Text.Replace("\n", " ")}");
        }

        var accuracy = (double)correct / inCorpus.Count;
        _out.WriteLine($"answer accuracy = {accuracy:P0} ({correct}/{inCorpus.Count})");
        Assert.True(accuracy >= AnswerAccuracyGate, $"answer accuracy {accuracy:P0} < gate {AnswerAccuracyGate:P0}");
    }

    [Fact]
    public async Task Refusal_accuracy_meets_gate()
    {
        if (Skip()) return;

        var outCorpus = EvalData.Cases.Where(c => !c.InCorpus).ToList();
        var refused = 0;

        foreach (var c in outCorpus)
        {
            var ans = await _fx.Rag.AskAsync(c.Question);
            var didRefuse = !ans.Grounded;
            if (didRefuse) refused++;
            _out.WriteLine($"[refusal] {(didRefuse ? "REFUSED " : "LEAKED  ")} {c.Question} -> {ans.Text.Replace("\n", " ")}");
        }

        var accuracy = (double)refused / outCorpus.Count;
        _out.WriteLine($"refusal accuracy = {accuracy:P0} ({refused}/{outCorpus.Count})");
        Assert.True(accuracy >= RefusalAccuracyGate, $"refusal accuracy {accuracy:P0} < gate {RefusalAccuracyGate:P0}");
    }

    [Fact]
    public async Task Faithfulness_meets_gate()
    {
        if (Skip()) return;

        var inCorpus = EvalData.Cases.Where(c => c.InCorpus).ToList();
        var faithful = 0;

        foreach (var c in inCorpus)
        {
            var ans = await _fx.Rag.AskAsync(c.Question);
            var supported = await JudgeSupportedAsync(c.Question, ans.Text);
            if (supported) faithful++;
            _out.WriteLine($"[faithful] {(supported ? "YES" : "NO ")} {c.Question}");
        }

        var score = (double)faithful / inCorpus.Count;
        _out.WriteLine($"faithfulness = {score:P0} ({faithful}/{inCorpus.Count})");
        Assert.True(score >= FaithfulnessGate, $"faithfulness {score:P0} < gate {FaithfulnessGate:P0}");
    }

    // LLM-as-judge: is the answer supported by the retrieved context for this question?
    private async Task<bool> JudgeSupportedAsync(string question, string answer)
    {
        var embedded = await _fx.Embeddings.GenerateAsync(new[] { question });
        var hits = await _fx.Store.SearchAsync(embedded[0].Vector, topK: 5);
        var context = string.Join("\n---\n", hits.Select(h => h.Chunk.Text));

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System,
                "You are a strict grader. Reply with a single word: YES if the ANSWER is fully " +
                "supported by the CONTEXT, otherwise NO."),
            new(ChatRole.User, $"CONTEXT:\n{context}\n\nANSWER:\n{answer}\n\nIs the answer supported?"),
        };

        var verdict = await _fx.Chat.GetResponseAsync(messages);
        return verdict.Text?.TrimStart().StartsWith("YES", StringComparison.OrdinalIgnoreCase) == true;
    }
}
