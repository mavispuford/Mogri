using System.Diagnostics.CodeAnalysis;
using LiteDB;
using Mogri.Models;

namespace Mogri.Helpers;

/// <summary>
/// Builds explicit LiteDB <see cref="BsonMapper"/> instances with trimming preservation hints
/// so entity mapping stays intact in Release/AOT builds.
/// </summary>
public static class LiteDbMapperFactory
{
    /// <summary>
    /// Creates a <see cref="BsonMapper"/> explicitly configured for <see cref="HistoryEntity"/>.
    /// </summary>
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicProperties, typeof(HistoryEntity))]
    public static BsonMapper CreateHistoryMapper()
    {
        var mapper = new BsonMapper();
        mapper.Entity<HistoryEntity>()
            .Id(x => x.Id, autoId: true)
            .Field(x => x.ImageFileName, nameof(HistoryEntity.ImageFileName))
            .Field(x => x.ThumbnailFileName, nameof(HistoryEntity.ThumbnailFileName))
            .Field(x => x.UserPrompt, nameof(HistoryEntity.UserPrompt))
            .Field(x => x.NegativePrompt, nameof(HistoryEntity.NegativePrompt))
            .Field(x => x.CreatedAt, nameof(HistoryEntity.CreatedAt))
            .Field(x => x.IsHidden, nameof(HistoryEntity.IsHidden));

        return mapper;
    }

    /// <summary>
    /// Creates a <see cref="BsonMapper"/> explicitly configured for <see cref="PromptStyleEntity"/>.
    /// </summary>
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicProperties, typeof(PromptStyleEntity))]
    public static BsonMapper CreatePromptStyleMapper()
    {
        var mapper = new BsonMapper();
        mapper.Entity<PromptStyleEntity>()
            .Id(x => x.Id, autoId: true)
            .Field(x => x.Name, nameof(PromptStyleEntity.Name))
            .Field(x => x.Prompt, nameof(PromptStyleEntity.Prompt))
            .Field(x => x.NegativePrompt, nameof(PromptStyleEntity.NegativePrompt));

        return mapper;
    }
}
