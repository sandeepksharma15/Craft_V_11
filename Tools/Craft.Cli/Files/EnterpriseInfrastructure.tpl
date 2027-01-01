using Infrastructure;

namespace CraftModules.__Entity__;

public sealed class __Entity__Repository(RecordsDb db)
    : RecordRepository(db, __Entity__Definition.Key), I__Entity__Repository;
