namespace ALMora.Shared.Contracts;

public enum JobStatus
{
    Created,
    WaitingForFiles,
    Queued,
    Processing,
    Completed,
    Failed
}

public enum JobStage
{
    Uploading,
    Extracting,
    ChunkingEmbedding,
    Cleaning,
    GeneratingBacklog,
    GeneratingTests,
    Traceability,
    Completed
}

public enum FileType
{
    PDF,
    MSG,
    TXT,
    PASTED_TEXT,
    TRANSCRIPT
}

public enum Priority
{
    Must,
    Should,
    Could,
    Wont
}

public enum PbiSize
{
    S,
    M,
    L,
    XL
}

public enum TestType
{
    Functional,
    Negative,
    Integration,
    Edge
}

public enum PbiStatus
{
    Generated,
    InsufficientEvidence
}

public enum TestStatus
{
    Generated,
    InsufficientEvidence
}
