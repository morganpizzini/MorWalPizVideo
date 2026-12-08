using MongoDB.Driver;

namespace MorWalPizVideo.Domain.Feedback;

public static class MongoDiagnosticExceptionInfo
{
    public static MongoException? Find(Exception? exception)
    {
        if (exception is null)
            return null;

        var pending = new Queue<Exception>();
        var visited = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        pending.Enqueue(exception);

        for (var inspected = 0; pending.Count > 0 && inspected < 16; inspected++)
        {
            var current = pending.Dequeue();
            if (!visited.Add(current))
                continue;
            if (current is MongoException mongoException)
                return mongoException;

            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                    pending.Enqueue(inner);
            }
            else if (current.InnerException is not null)
            {
                pending.Enqueue(current.InnerException);
            }
        }

        return null;
    }

    public static int? GetErrorCode(MongoException exception) => exception switch
    {
        MongoCommandException commandException => commandException.Code,
        MongoWriteException writeException => writeException.WriteError?.Code,
        _ => null
    };
}
