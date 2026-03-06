# ALMora - AI-native Application Lifecycle Management Platform

ALMora is a multi-agent backend that converts unstructured documents (PDFs, emails, transcripts) into structured **Product Backlog Items (PBIs)** and **Test Cases** with full evidence traceability and page-level citations.

## Architecture

```
┌────────────┐    ┌────────────┐    ┌──────────────┐    ┌──────────────┐
│   Upload   │───▶│ Ingestion  │───▶│  Extraction  │───▶│  Chunking +  │
│   Sources  │    │   Agent    │    │    Agent     │    │  Embedding   │
└────────────┘    └────────────┘    └──────────────┘    └──────┬───────┘
                                                               │
┌────────────┐    ┌────────────┐    ┌──────────────┐    ┌──────▼───────┐
│ Traceability│◀──│   Test     │◀──│   Backlog    │◀──│   Cleaning   │
│   Agent    │    │ Generation │    │  Generation  │    │    Agent     │
└────────────┘    └────────────┘    └──────────────┘    └──────────────┘
```

## Tech Stack

| Component | Technology |
|-----------|-----------|
| API | ASP.NET Core 8 Web API |
| Worker | .NET 8 Worker Service |
| Database | PostgreSQL 16 + pgvector |
| Message Queue | RabbitMQ 3.13 |
| Object Storage | MinIO (S3 compatible) |
| LLM (Cleaning) | Ollama - gemma3:1b |
| LLM (Generation) | Ollama - qwen2.5:3b-instruct |
| Embeddings | Ollama - nomic-embed-text |
| Real-time | SignalR |

## Quick Start

### Prerequisites
- Docker & Docker Compose v2

### Run
```bash
docker compose up --build
```

### Access Points
| Service | URL |
|---------|-----|
| **API Swagger** | http://localhost:5000/swagger |
| **API Health** | http://localhost:5000/health |
| **RabbitMQ Management** | http://localhost:15672 (guest/guest) |
| **MinIO Console** | http://localhost:9001 (minioadmin/minioadmin) |
| **Ollama** | http://localhost:11434 |

## API Usage

### 1. Create a Job
```bash
$job = Invoke-RestMethod -Method POST http://localhost:5000/jobs
$job.jobId
# Response: { "jobId": "uuid", "status": "WaitingForFiles" }
```

### 2. Upload Sources (max 3 per job)
```bash
# Upload a PDF
curl.exe -X POST "http://localhost:5000/jobs/$($job.jobId)/sources/upload" 
  -F "filename.pdf"

# Or paste text
curl -X POST http://localhost:5000/jobs/{jobId}/sources/paste \
  -H "Content-Type: application/json" \
  -d '{"text":"User requirements text...", "type":"PASTED_TEXT"}'
```

### 3. Finalize & Start Pipeline
```bash
Invoke-RestMethod -Method POST "http://localhost:5000/jobs/$($job.jobId)/finalize"
# Pipeline starts: Extraction → Chunking → Cleaning → Backlog Gen → Test Gen → Traceability
```

### 4. Monitor Progress (SignalR)
Connect to `ws://localhost:5000/hubs/jobs` and join the job group:
```javascript
connection.invoke("JoinJobGroup", jobId);
connection.on("JobStageChanged", (data) => console.log(data));
connection.on("BacklogReady", (data) => console.log(data));
connection.on("TestsReady", (data) => console.log(data));
```

### 5. Retrieve Results
```bash
# Get PBIs
curl http://localhost:5000/jobs/{jobId}/pbis

# Get PBI details with trace links
curl http://localhost:5000/pbis/{pbiId}

# Get test cases for a PBI
curl http://localhost:5000/pbis/{pbiId}/tests

# Get traceability graph
curl http://localhost:5000/jobs/{jobId}/traceability
```

### 6. Export
```bash
curl http://localhost:5000/jobs/{jobId}/export/backlog.csv -o backlog.csv
curl http://localhost:5000/jobs/{jobId}/export/tests.csv -o tests.csv
curl http://localhost:5000/jobs/{jobId}/export/traceability.json -o trace.json
```

## API Endpoints

| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/jobs` | Create new job |
| GET | `/jobs/{jobId}` | Get job status |
| POST | `/jobs/{jobId}/sources/upload` | Upload file source |
| POST | `/jobs/{jobId}/sources/paste` | Paste text source |
| GET | `/jobs/{jobId}/sources` | List sources |
| POST | `/jobs/{jobId}/finalize` | Start pipeline |
| GET | `/jobs/{jobId}/pbis` | List PBIs |
| GET | `/pbis/{pbiId}` | Get PBI details |
| GET | `/pbis/{pbiId}/tests` | Get test cases |
| GET | `/jobs/{jobId}/traceability` | Get traceability graph |
| GET | `/jobs/{jobId}/export/backlog.csv` | Export backlog CSV |
| GET | `/jobs/{jobId}/export/tests.csv` | Export tests CSV |
| GET | `/jobs/{jobId}/export/traceability.json` | Export traceability JSON |
| GET | `/health` | Health check |

## Multi-Agent Pipeline

Each agent communicates via RabbitMQ using structured A2A JSON messages:

1. **Ingestion Agent** - Validates sources, publishes extraction requests
2. **Extraction Agent** - PDF (PdfPig), MSG (MsgReader), TXT extraction with page numbers
3. **Chunking + Embedding Agent** - Splits text (800-1200 chars, 150 overlap), stores embeddings in pgvector
4. **Cleaning Agent** - Uses gemma3:1b to normalize text and extract requirements
5. **Backlog Generation Agent** - Uses qwen2.5:3b-instruct with RAG to generate PBIs with evidence citations
6. **Test Generation Agent** - Generates test cases mapped to PBIs with evidence per step
7. **Traceability Agent** - Validates and materializes Source→Chunk→PBI→Test chain

## Key Features

- **Evidence-grounded**: Every PBI and test case must cite sources with pageIndex
- **VectorDB/RAG**: pgvector for semantic search during generation
- **Idempotent**: ProcessedMessages table prevents duplicate processing
- **DLQ**: Dead letter queues for all RabbitMQ queues
- **Real-time**: SignalR for live job progress updates
- **Fault-tolerant**: Polly retry policies, health checks

## Project Structure

```
ALMora-v2/
├── ALMora.sln
├── docker-compose.yml
├── shared/                          # Shared library
│   ├── Contracts/                   # Enums, A2A messages, config
│   ├── Data/                        # EF Core entities, DbContext
│   └── Infrastructure/              # MinIO, Ollama, VectorSearch, RabbitMQ
├── backend-api/                     # ASP.NET Core Web API
│   ├── Controllers/                 # REST endpoints
│   ├── InternalControllers/         # Worker → API callbacks
│   ├── Hubs/                        # SignalR hub
│   ├── Services/                    # Business logic
│   ├── Middleware/                   # Correlation ID
│   └── Data/Migrations/             # EF Core migrations
└── worker-service/                  # .NET Worker Service
    ├── Agents/                      # 7 processing agents
    └── Messaging/                   # RabbitMQ consumer base
```
