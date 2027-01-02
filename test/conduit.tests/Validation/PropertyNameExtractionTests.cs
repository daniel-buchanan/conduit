using conduit.validation;
using Xunit;

namespace conduit.tests.Validation;

public class PropertyNameExtractionTests
{
    public class Address
    {
        public string? City { get; set; }
    }

    // Kept separate from the validators' own request types below: this one backs only the direct
    // RuleBuilder expression test (no ModelValidator involved), while each validator gets its own request
    // type so a WithValidatorsFromAssembly scan elsewhere in the suite never sees two of them target the
    // same (TRequest, TResponse) pair and trips the ValidatorAlreadyRegisteredException guard from ADR-0003.
    public class RequestWithAddress : IRequest<object>
    {
        public string? Name { get; set; }
        public Address? Address { get; set; }
    }

    public class TopLevelRequest : IRequest<object>
    {
        public Address? Address { get; set; }
    }

    [Fact]
    public void Should_Sets_PropertyName_From_Top_Level_Member_Access()
    {
        // Arrange
        var validator = new TopLevelValidator();
        var request = new TopLevelRequest { Address = null };

        // Act
        var result = validator.Validate(request);

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("Address", result.Errors![0].PropertyName);
    }

    public class TopLevelValidator : ModelValidator<TopLevelRequest, object>
    {
        protected override void AddRules(IRuleBuilder<TopLevelRequest> ruleBuilder)
            => ruleBuilder.Should(x => x.Address).NotBe().Null();
    }

    public class NestedRequest : IRequest<object>
    {
        public Address? Address { get; set; }
    }

    [Fact]
    public void Should_Sets_PropertyName_To_Full_Dotted_Path_For_Nested_Member_Access()
    {
        // Arrange
        var validator = new NestedValidator();
        var request = new NestedRequest { Address = new Address { City = null } };

        // Act
        var result = validator.Validate(request);

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("Address.City", result.Errors![0].PropertyName);
    }

    public class NestedValidator : ModelValidator<NestedRequest, object>
    {
        protected override void AddRules(IRuleBuilder<NestedRequest> ruleBuilder)
            => ruleBuilder.Should(x => x.Address!.City).NotBe().Null();
    }

    [Fact]
    public void Should_Treats_A_Null_Intermediate_In_A_Nested_Path_As_The_Leaf_Property_Being_Null()
    {
        // Arrange: Address itself is null (not just City), so the compiled x => x.Address.City delegate hits
        // a null intermediate partway down the chain rather than a null leaf. That must be treated the same
        // as the leaf property being null — not crash the whole validation with a NullReferenceException.
        var validator = new NestedValidator();
        var request = new NestedRequest { Address = null };

        // Act
        var result = validator.Validate(request);

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("Address.City", result.Errors![0].PropertyName);
    }

    [Fact]
    public void Should_Throws_When_Expression_Contains_A_Method_Call()
    {
        // Arrange
        var ruleBuilder = new RuleBuilder<RequestWithAddress>();

        // Act
        var act = () => ruleBuilder.Should(x => x.Name!.Trim());

        // Assert
        Assert.Throws<ArgumentException>(act);
    }

    public class RequestWithItems : IRequest<object>
    {
        public string[]? Items { get; set; }
    }

    [Fact]
    public void Should_Throws_When_Expression_Contains_An_Indexer()
    {
        // Arrange: an indexer compiles to a MethodCallExpression (or, for arrays, an ArrayIndex
        // BinaryExpression) rather than a MemberExpression, so it must be rejected the same as a method call.
        var ruleBuilder = new RuleBuilder<RequestWithItems>();

        // Act
        var act = () => ruleBuilder.Should(x => x.Items![0]);

        // Assert
        Assert.Throws<ArgumentException>(act);
    }

    public class NullableStringRequest : IRequest<object>
    {
        public string? Name { get; set; }
    }

    [Fact]
    public void Should_String_Overload_Accepts_Nullable_Property_Without_Null_Forgiving_Operator()
    {
        // Arrange
        var validator = new NullableStringValidator();
        var request = new NullableStringRequest { Name = null };

        // Act
        var result = validator.Validate(request);

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("Name", result.Errors![0].PropertyName);
    }

    public class NullableStringValidator : ModelValidator<NullableStringRequest, object>
    {
        protected override void AddRules(IRuleBuilder<NullableStringRequest> ruleBuilder)
            => ruleBuilder.Should(x => x.Name).NotBe().Null();
    }

    public class ValueTypeRequest : IRequest<object>
    {
        public int Count { get; set; }
    }

    [Fact]
    public void Should_Extracts_PropertyName_Through_A_Boxing_Convert_Node_For_A_Value_Type_Property()
    {
        // Arrange: an explicit TProperty of `object` (narrower than the actual `int` property) forces the
        // compiler to box the member access in a Convert node, exercising PropertyNameExtractor's
        // Convert-unwrapping branch.
        var validator = new ValueTypeValidator();
        var request = new ValueTypeRequest { Count = 5 };

        // Act
        var result = validator.Validate(request);

        // Assert
        Assert.False(result.IsValid);
        Assert.Equal("Count", result.Errors![0].PropertyName);
    }

    public class ValueTypeValidator : ModelValidator<ValueTypeRequest, object>
    {
        protected override void AddRules(IRuleBuilder<ValueTypeRequest> ruleBuilder)
            => ruleBuilder.Should<object>(x => x.Count).Be().EqualTo(99, "Count must equal 99.");
    }

    public class BuggyGetterRequest : IRequest<object>
    {
        private readonly string? _backing = null;

        // A getter with its own bug: a NullReferenceException raised *inside* user code, not by a null
        // intermediate in the member chain.
        public string Broken => _backing!.Trim();
    }

    [Fact]
    public void Should_Not_Swallow_A_NullReferenceException_Thrown_Inside_A_Property_Getter()
    {
        // Arrange: ADR-0013's null-safety covers null intermediates only; a getter's own bug must still
        // surface instead of being silently treated as a null value.
        var validator = new BuggyGetterValidator();

        // Act
        void Act() => validator.Validate(new BuggyGetterRequest());

        // Assert
        Assert.Throws<NullReferenceException>(Act);
    }

    public class BuggyGetterValidator : ModelValidator<BuggyGetterRequest, object>
    {
        protected override void AddRules(IRuleBuilder<BuggyGetterRequest> ruleBuilder)
            => ruleBuilder.Should(x => x.Broken).NotBe().Null();
    }

    public class Stay
    {
        public DateTime? CheckIn { get; set; }
    }

    public class NullableValueTypeRequest : IRequest<object>
    {
        public Stay? Stay { get; set; }
    }

    public class NullableValueTypeValidator : ModelValidator<NullableValueTypeRequest, object>
    {
        protected override void AddRules(IRuleBuilder<NullableValueTypeRequest> ruleBuilder)
            => ruleBuilder.Should(x => x.Stay!.CheckIn!.Value.Year).Be().EqualTo(2027, "Year must be 2027.");
    }

    [Theory]
    [InlineData(2027, true)]
    [InlineData(2026, false)]
    [InlineData(null, false)]
    public void Should_Walk_Through_A_Nullable_Value_Type_In_The_Middle_Of_The_Chain(int? year, bool expectValid)
    {
        // Arrange: a null DateTime? partway down the chain stops the walk, as a null reference does (ADR-0013).
        var request = new NullableValueTypeRequest
        {
            Stay = new Stay { CheckIn = year is null ? null : new DateTime(year.Value, 1, 1) },
        };

        // Act
        var result = new NullableValueTypeValidator().Validate(request);

        // Assert
        Assert.Equal(expectValid, result.IsValid);
        if (!expectValid) Assert.Equal("Stay.CheckIn.Value.Year", result.Errors![0].PropertyName);
    }
}
