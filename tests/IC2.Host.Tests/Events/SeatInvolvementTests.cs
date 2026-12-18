using System.Reflection;
using IC2.Engine.Core;
using IC2.Host.Events;
using Xunit;

namespace IC2.Host.Tests.Events;

public sealed class SeatInvolvementTests
{
    [Fact]
    public void Every_id_property_of_every_engine_event_is_read_and_no_free_text_property_is()
    {
        var eventTypes = typeof(DomainEvent).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(DomainEvent).IsAssignableFrom(type))
            .ToArray();
        var properties = eventTypes
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(property => property.PropertyType == typeof(string))
            .ToArray();

        Assert.NotEmpty(properties);
        Assert.All(
            properties.Where(property => property.Name.EndsWith("Id", StringComparison.Ordinal) || property.Name.EndsWith("Nation", StringComparison.Ordinal)),
            property => Assert.True(SeatInvolvement.IsIdProperty(property), property.DeclaringType!.Name + "." + property.Name));
        Assert.All(
            properties.Where(property => property.Name.EndsWith("Name", StringComparison.Ordinal)),
            property => Assert.False(SeatInvolvement.IsIdProperty(property), property.DeclaringType!.Name + "." + property.Name));
        Assert.Contains(properties, property => property.Name == "ConqueredNation" && SeatInvolvement.IsIdProperty(property));
    }
}