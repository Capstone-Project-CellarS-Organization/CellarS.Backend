# AI feature ideas for CellarS

This is a planning document for AI features that build on the existing AWS Bedrock integration. It is not a claim that the features below are already implemented. The current backend registers `BedrockAiService` and exposes it through `AiController`; verify the available endpoint behavior before building a client around it.

## Current foundation

- AWS Bedrock service: `CellarS.Backend/Services/BedrockAiService.cs`
- API controller: `CellarS.Backend/Controllers/AiController.cs`
- Service registration: `CellarS.Backend/Program.cs`
- Existing app areas that can use AI: book discovery, PDF reading, reader notes, educator progress views, and publisher catalog management.

## Good next features

### 1. Ask a question about the book currently being read

Let a reader ask a question about a selected book. Retrieve only passages from that book, answer from those passages, and show page or section references next to the answer. If the retrieved text does not support an answer, say so instead of guessing.

**Why it fits:** It extends the reader and notes experience and is easy to demonstrate with a small set of test books.

**Acceptance checks:** The answer cites source pages; a question unrelated to the book is declined or clearly marked as outside the source; one user's uploaded or private content is never searchable by another user.

### 2. Generate a reading study guide

Create a short chapter summary, key terms, and a small set of comprehension questions for a chosen book or chapter. Keep each generated item linked to the pages that support it. Let the reader regenerate or dismiss the guide without changing the source book.

**Why it fits:** It reuses grounded book retrieval and benefits both students and general readers.

**Acceptance checks:** The guide is scoped to the selected book and chapter; unsupported facts are omitted; generated questions have answer keys and source references; generation failures leave the reading screen usable.

### 3. Educator progress summaries

Summarize class-level reading progress for the educator's own classes: students who may need follow-up, books with low completion, and changes since the previous reporting period. Start with aggregate trends and link each claim to the underlying progress records. Do not make high-impact decisions or label a student as incapable based on a model output.

**Why it fits:** The project includes educator progress and analytics work, while a concise explanation can make existing metrics easier to interpret.

**Acceptance checks:** Only authorized educators can request summaries for their classes; every numeric claim matches the source data; the UI distinguishes measured facts from generated suggestions; small groups are handled carefully to avoid exposing an individual through aggregates.

### 4. Explain recommendations

For each recommended book, show a brief reason such as matching a reader-selected topic or a previously enjoyed genre. Use existing catalog and preference data; let readers edit their interests and dismiss recommendations.

**Why it fits:** It makes discovery easier to understand and gives users control over personalization.

**Acceptance checks:** Reasons refer to real catalog or preference fields; recommendations exclude unavailable or unapproved titles; users can turn personalization off.

### 5. Accessibility reading support

Offer optional plain-language explanations for a selected passage, vocabulary definitions, and translation of a short excerpt. Keep the original passage visible and make the generated version clearly optional. Consider text-to-speech as a separate feature so it can use platform accessibility APIs.

**Why it fits:** It supports the reader experience without replacing the source text.

**Acceptance checks:** The original text is preserved; output is labeled as AI-generated; selected text is sent only to the configured service and is not logged with account identifiers or tokens.

## Suggested implementation order

1. Improve the existing simplify flow with clear loading, error, retry, and cancellation states.
2. Add source-grounded “Ask this book” with page references.
3. Reuse that retrieval path for study guides.
4. Add educator summaries only after confirming class-level authorization and the correctness of the underlying progress data.

This order creates a useful demo while keeping the riskiest feature (student-level interpretation) behind explicit access checks and verifiable source data.

## Shared engineering requirements

- Keep AWS credentials and model configuration on the server; never ship secrets in the iOS app.
- Authorize every request against the signed-in user's role, class membership, and book access. A hidden UI control is not authorization.
- Treat book text and user notes as untrusted input. Do not let embedded text override system instructions or expose other records.
- Bound input size, output size, request rate, and model cost; add cancellation and timeouts.
- Avoid logging prompts, full book passages, tokens, or personal student data. Log request IDs, timing, and safe error categories instead.
- Make generated content visibly distinct from verified catalog facts and provide a useful fallback when the model is unavailable.
- Use deterministic tests for authorization, request validation, response parsing, and failure handling. Keep model calls behind an interface so these tests do not require AWS access.
