# LlmChat — Grounded RAG over your documents

Ask questions about your own documents and get answers **with citations** — or an
honest "I couldn't find this in the provided documents" when the answer isn't there.
A backend RAG service in C# / .NET 9, built on **Microsoft.Extensions.AI**, with a
first-class **evaluation harness** that measures whether answers are actually grounded.

> Consolidated from three earlier learning repos (LlmChat, Agentic-Researcher,
> AI-Agent-Suite) into one deployable service with a single, real job to do.

---

## What it does

1. **Ingest** documents (files, folders, or raw text) → chunk → embed → store.
2. **Ask** a natural-language question → retrieve the most relevant chunks →
   answer **only** from that context, citing sources as `[1] [2]`.
3. **Refuse** to answer when retrieval is weak, instead of hallucinating.
4. **Evaluate** the whole pipeline against a labelled dataset with quality gates.

## Tech stack (current)

| Concern | Choice |
| --- | --- |
| LLM + embeddings abstraction | **Microsoft.Extensions.AI 10.x** (`IChatClient`, `IEmbeddingGenerator`) |
| Provider | Google Gemini (`gemini-2.0-flash` + `text-embedding-004`) |
| Vector store | SQLite + in-process cosine (zero native deps; swappable for Qdrant/sqlite-vec) |
| API | ASP.NET Core Minimal API (incl. SSE streaming) |
| Eval harness | xUnit (`dotnet test`) with retrieval / answer / refusal / faithfulness scorers |
| Runtime | .NET 9, containerised |

## Projects

- `LlmChat.Core` — domain models + interfaces (`IChunker`, `IVectorStore`, `IDocumentIngestor`, `IRagService`)
- `LlmChat.Providers.Gemini` — `GeminiChatClient` + `GeminiEmbeddingGenerator` on Microsoft.Extensions.AI
- `LlmChat.Rag` — chunker, SQLite vector store, ingestor, grounded RAG service
- `LlmChat.Api` — Minimal API: `/ingest`, `/chat`, `/chat/stream`, `/health`
- `LlmChat.Console` — CLI for `ingest` / `ask` / interactive REPL
- `LlmChat.Evals` — the evaluation suite (offline + live)

---

## Quick start

```bash
# 1. Configure a Gemini API key (free tier: https://ai.google.dev)
export GEMINI_API_KEY="your_key"
# or: dotnet user-secrets set "Providers:Gemini:ApiKey" "your_key" --project LlmChat.Console

# 2. Ingest some documents
dotnet run --project LlmChat.Console -- ingest ./docs

# 3. Ask
dotnet run --project LlmChat.Console -- ask "What is our remote-work policy?"
```

### As a service

```bash
dotnet run --project LlmChat.Api          # http://localhost:5xxx

curl -X POST localhost:5000/ingest -H 'content-type: application/json' \
  -d '{"source":"policy.md","text":"New employees get 15 days PTO..."}'

curl -X POST localhost:5000/chat -H 'content-type: application/json' \
  -d '{"question":"How much PTO do new hires get?"}'
# => { "text": "New hires get 15 days... [1]", "citations": [...], "grounded": true }
```

### Docker

```bash
docker build -t llmchat-api .
docker run -e GEMINI_API_KEY="your_key" -p 8080:8080 llmchat-api
```

---

## Evaluation

The eval suite is the point, not an afterthought. It ships a labelled corpus and
scores four dimensions against gates that fail the build on regression:

| Scorer | Question it answers | Gate |
| --- | --- | --- |
| **Retrieval recall@k** | Did we retrieve the chunk that holds the answer? | ≥ 80% |
| **Answer accuracy** | Is the expected fact present, and grounded? | ≥ 75% |
| **Refusal accuracy** | Do out-of-corpus questions get refused, not hallucinated? | 100% |
| **Faithfulness** | (LLM-judge) Is the answer supported by the retrieved context? | ≥ 80% |

```bash
# Offline tests (chunking + vector ranking) run with no key:
dotnet test

# Live scorers run when a key is present:
GEMINI_API_KEY="your_key" dotnet test
```

Without a key, the live scorers skip and the deterministic offline retrieval tests
still verify the chunker and vector store.

---

## Roadmap

- [ ] Deploy to Azure Container Apps; key via Key Vault + managed identity
- [ ] Swap SQLite cosine for sqlite-vec / Qdrant at scale
- [ ] Per-document delete/re-index; ingestion of PDF/HTML
- [ ] Conversation memory for multi-turn follow-ups

## License

MIT
