# AI

MediaRiffle can ask a language model on a server you give it. It's off until an admin sets it up, and everything else
works without it.

## Setting it up

Under **Admin → AI**:

| Setting | What it is |
| --- | --- |
| Server | `Ollama`, or `OpenAI-style` for anything with OpenAI's API (llama.cpp's `llama-server`, vLLM, LM Studio, OpenAI) |
| Address | The server's address without a path, such as `http://server:11434`. MediaRiffle's server connects to it, not the browser |
| Backup address | Asked when the first can't be reached, takes too long or fails; same kind of server, model and key |
| Model | Its name on the server, such as `qwen3:8b` |
| API key | Sent as `Authorization: Bearer …`. It's stored encrypted and never shown again |
| Thinking | How long the model may think first. *Off* suits small jobs on a slow card; a model that can't switch it off uses its least |
| Context | The model's context window in tokens. With Ollama it's sent as `num_ctx`; leave it empty for the server's own, which is then taken to be 8192 |
| Answer within | How long to wait for an answer, loading the model included |

**Save and test** asks each address a small question and says what came back. Tick **On** when it works.

## What is sent

What the user typed, and names from the library (songs, albums, artists, genres, years) with that user's ratings. Never
files, accounts or addresses. With a hosted service, that goes to the service.
