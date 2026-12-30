# 11: AI settings

Status: resolved
Blocked by: 02

Spec: [spec.md](../spec.md), sections: AI categorization: Settings

## Goal

The user configures and tests an LLM endpoint.

## Acceptance criteria

- [x] URL, model, optional API key and threshold (default 70%) are saved per user
- [x] The connection test reports success or an understandable error, including on timeout
- [x] The API never returns the key, only whether one is set; the key never appears in logs
- [x] The page warns that a cloud service receives transaction data
- [x] The README gives example settings for LM Studio and Ollama, including access from inside the container
