using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Magic.ArchitectureAnalyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AiSanitizedViewAnalyzer : DiagnosticAnalyzer
{
    public const string ForbiddenBattleStateReferenceId = "MAGICARCH004";

    private const string AiPathSegment = "/scripts/systems/battle/ai/";
    private const string AiPathPrefix = "scripts/systems/battle/ai/";
    private const string BridgePathSegment = "/scripts/systems/battle/ai/_sanitized_bridge/";
    private const string BridgePathPrefix = "scripts/systems/battle/ai/_sanitized_bridge/";
    private const string MutationFilePrefix = "BattleAiMutation";

    internal static readonly DiagnosticDescriptor ForbiddenBattleStateReference = new(
        ForbiddenBattleStateReferenceId,
        "Battle AI must not reference BattleState directly",
        "Battle AI file '{0}' must not reference '{1}' directly via {2}; use 'SanitizedBattleView' or '_sanitized_bridge/'",
        "Architecture",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(ForbiddenBattleStateReference);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(startContext =>
        {
            INamedTypeSymbol? battleState =
                startContext.Compilation.GetTypeByMetadataName("BattleState");
            INamedTypeSymbol? detachedPreviewState =
                startContext.Compilation.GetTypeByMetadataName("BattleDetachedPreviewState");
            if (battleState == null && detachedPreviewState == null)
                return;

            var forbiddenTypes = new ForbiddenTypeSet(battleState, detachedPreviewState);

            startContext.RegisterSymbolAction(
                symbolContext => AnalyzeSymbol(symbolContext, forbiddenTypes),
                SymbolKind.NamedType,
                SymbolKind.Method,
                SymbolKind.Property,
                SymbolKind.Field,
                SymbolKind.Event
            );
            startContext.RegisterOperationBlockAction(
                operationContext => AnalyzeOperationBlock(operationContext, forbiddenTypes)
            );
        });
    }

    internal static bool IsEnforcedAiFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        string normalized = filePath!.Replace('\\', '/');
        bool inAiDirectory =
            normalized.IndexOf(AiPathSegment, StringComparison.OrdinalIgnoreCase) >= 0
            || normalized.StartsWith(AiPathPrefix, StringComparison.OrdinalIgnoreCase);
        if (!inAiDirectory)
            return false;

        bool inSanitizedBridge =
            normalized.IndexOf(BridgePathSegment, StringComparison.OrdinalIgnoreCase) >= 0
            || normalized.StartsWith(BridgePathPrefix, StringComparison.OrdinalIgnoreCase);
        if (inSanitizedBridge)
            return false;

        int lastSlash = normalized.LastIndexOf('/');
        string fileName = lastSlash >= 0 ? normalized.Substring(lastSlash + 1) : normalized;
        if (fileName.StartsWith(MutationFilePrefix, StringComparison.OrdinalIgnoreCase))
            return false;

        return true;
    }

    internal static string FormatReportedPath(string filePath)
    {
        string normalized = filePath.Replace('\\', '/');
        int aiIndex = normalized.IndexOf(AiPathSegment, StringComparison.OrdinalIgnoreCase);
        if (aiIndex >= 0)
            return normalized.Substring(aiIndex + 1);
        return normalized;
    }

    private static void AnalyzeSymbol(
        SymbolAnalysisContext context,
        ForbiddenTypeSet forbiddenTypes
    )
    {
        context.CancellationToken.ThrowIfCancellationRequested();
        ISymbol symbol = context.Symbol;
        if (
            symbol is IMethodSymbol associatedMethod
            && associatedMethod.AssociatedSymbol is IPropertySymbol or IEventSymbol
        )
        {
            return;
        }
        if (
            symbol is IFieldSymbol associatedField
            && associatedField.AssociatedSymbol is IPropertySymbol or IEventSymbol
        )
        {
            return;
        }

        ImmutableArray<Location> enforcedLocations = symbol.Locations
            .Where(IsEnforcedLocation)
            .ToImmutableArray();
        if (enforcedLocations.IsEmpty)
            return;

        var reported = new HashSet<(SyntaxTree?, TextSpan)>();

        void CheckType(ITypeSymbol? type, Location location, string referenceKind)
        {
            if (!IsEnforcedLocation(location))
                return;
            string? forbiddenName = forbiddenTypes.TryGetForbiddenTypeName(type);
            if (forbiddenName == null)
                return;
            ReportUnique(context.ReportDiagnostic, reported, location, forbiddenName, referenceKind);
        }

        void CheckAttributes(ImmutableArray<AttributeData> attributes, Location location)
        {
            foreach (AttributeData attribute in attributes)
                CheckType(attribute.AttributeClass, location, "attribute");
        }

        void CheckTypeParameters(
            ImmutableArray<ITypeParameterSymbol> typeParameters,
            Location location
        )
        {
            foreach (ITypeParameterSymbol typeParameter in typeParameters)
            {
                foreach (ITypeSymbol constraintType in typeParameter.ConstraintTypes)
                    CheckType(constraintType, location, "generic constraint");
            }
        }

        foreach (Location location in enforcedLocations)
        {
            CheckAttributes(symbol.GetAttributes(), location);
            switch (symbol)
            {
                case INamedTypeSymbol namedType:
                    CheckType(namedType.BaseType, location, "base type");
                    foreach (INamedTypeSymbol interfaceType in namedType.Interfaces)
                        CheckType(interfaceType, location, "interface");
                    CheckTypeParameters(namedType.TypeParameters, location);
                    break;
                case IMethodSymbol method:
                    CheckType(method.ReturnType, location, "return type");
                    CheckAttributes(method.GetReturnTypeAttributes(), location);
                    CheckTypeParameters(method.TypeParameters, location);
                    foreach (IParameterSymbol parameter in method.Parameters)
                    {
                        Location paramLocation =
                            parameter.Locations.FirstOrDefault(IsEnforcedLocation) ?? location;
                        CheckType(parameter.Type, paramLocation, "parameter type");
                        CheckAttributes(parameter.GetAttributes(), paramLocation);
                    }
                    break;
                case IPropertySymbol property:
                    CheckType(property.Type, location, "property type");
                    foreach (IParameterSymbol parameter in property.Parameters)
                    {
                        Location paramLocation =
                            parameter.Locations.FirstOrDefault(IsEnforcedLocation) ?? location;
                        CheckType(parameter.Type, paramLocation, "indexer parameter");
                        CheckAttributes(parameter.GetAttributes(), paramLocation);
                    }
                    break;
                case IFieldSymbol field:
                    CheckType(field.Type, location, "field type");
                    break;
                case IEventSymbol eventSymbol:
                    CheckType(eventSymbol.Type, location, "event type");
                    break;
            }
        }
    }

    private static void AnalyzeOperationBlock(
        OperationBlockAnalysisContext context,
        ForbiddenTypeSet forbiddenTypes
    )
    {
        context.CancellationToken.ThrowIfCancellationRequested();
        var walker = new ForbiddenTypeOperationWalker(
            context,
            forbiddenTypes
        );
        foreach (IOperation operationBlock in context.OperationBlocks)
            walker.Visit(operationBlock);
    }

    internal static bool IsEnforcedLocation(Location? location) =>
        location != null
        && location.IsInSource
        && location.SourceTree != null
        && IsEnforcedAiFile(location.SourceTree.FilePath);

    internal static void ReportUnique(
        Action<Diagnostic> reportDiagnostic,
        HashSet<(SyntaxTree?, TextSpan)> reported,
        Location location,
        string forbiddenTypeName,
        string referenceKind
    )
    {
        if (!IsEnforcedLocation(location))
            return;
        if (!reported.Add((location.SourceTree, location.SourceSpan)))
            return;

        string reportedPath = FormatReportedPath(location.SourceTree!.FilePath);
        reportDiagnostic(
            Diagnostic.Create(
                ForbiddenBattleStateReference,
                location,
                reportedPath,
                forbiddenTypeName,
                referenceKind
            )
        );
    }

    internal sealed class ForbiddenTypeSet
    {
        private readonly INamedTypeSymbol? _battleState;
        private readonly INamedTypeSymbol? _detachedPreviewState;

        internal ForbiddenTypeSet(
            INamedTypeSymbol? battleState,
            INamedTypeSymbol? detachedPreviewState
        )
        {
            _battleState = battleState;
            _detachedPreviewState = detachedPreviewState;
        }

        internal string? TryGetForbiddenTypeName(ITypeSymbol? type) =>
            TryGetForbiddenTypeName(type, visited: null);

        private string? TryGetForbiddenTypeName(
            ITypeSymbol? type,
            HashSet<ISymbol?>? visited
        )
        {
            if (type == null)
                return null;

            switch (type)
            {
                case INamedTypeSymbol namedType:
                    if (
                        _battleState != null
                        && SymbolEqualityComparer.Default.Equals(
                            namedType.OriginalDefinition,
                            _battleState
                        )
                    )
                    {
                        return _battleState.Name;
                    }
                    if (
                        _detachedPreviewState != null
                        && SymbolEqualityComparer.Default.Equals(
                            namedType.OriginalDefinition,
                            _detachedPreviewState
                        )
                    )
                    {
                        return _detachedPreviewState.Name;
                    }

                    visited ??= new HashSet<ISymbol?>(SymbolEqualityComparer.Default);
                    if (!visited.Add(namedType))
                        return null;

                    string? containingMatch = TryGetForbiddenTypeName(
                        namedType.ContainingType,
                        visited
                    );
                    if (containingMatch != null)
                        return containingMatch;

                    foreach (ITypeSymbol typeArgument in namedType.TypeArguments)
                    {
                        string? argMatch = TryGetForbiddenTypeName(typeArgument, visited);
                        if (argMatch != null)
                            return argMatch;
                    }
                    return null;

                case IArrayTypeSymbol arrayType:
                    return TryGetForbiddenTypeName(arrayType.ElementType, visited);

                case IPointerTypeSymbol pointerType:
                    return TryGetForbiddenTypeName(pointerType.PointedAtType, visited);

                case IFunctionPointerTypeSymbol functionPointer:
                    string? returnMatch = TryGetForbiddenTypeName(
                        functionPointer.Signature.ReturnType,
                        visited
                    );
                    if (returnMatch != null)
                        return returnMatch;
                    foreach (IParameterSymbol parameter in functionPointer.Signature.Parameters)
                    {
                        string? paramMatch = TryGetForbiddenTypeName(parameter.Type, visited);
                        if (paramMatch != null)
                            return paramMatch;
                    }
                    return null;

                case ITypeParameterSymbol typeParameter:
                    visited ??= new HashSet<ISymbol?>(SymbolEqualityComparer.Default);
                    if (!visited.Add(typeParameter))
                        return null;
                    foreach (ITypeSymbol constraintType in typeParameter.ConstraintTypes)
                    {
                        string? constraintMatch = TryGetForbiddenTypeName(constraintType, visited);
                        if (constraintMatch != null)
                            return constraintMatch;
                    }
                    return null;

                default:
                    return null;
            }
        }
    }

    private sealed class ForbiddenTypeOperationWalker : OperationWalker
    {
        private readonly OperationBlockAnalysisContext _context;
        private readonly ForbiddenTypeSet _forbiddenTypes;
        private readonly HashSet<(SyntaxTree?, TextSpan)> _reported = new();
        private readonly CancellationToken _cancellationToken;

        internal ForbiddenTypeOperationWalker(
            OperationBlockAnalysisContext context,
            ForbiddenTypeSet forbiddenTypes
        )
        {
            _context = context;
            _forbiddenTypes = forbiddenTypes;
            _cancellationToken = context.CancellationToken;
        }

        public override void VisitArgument(IArgumentOperation operation)
        {
            CheckCancellation();
            if (operation.ArgumentKind == ArgumentKind.DefaultValue)
                return;
            base.VisitArgument(operation);
        }

        public override void VisitVariableDeclaration(IVariableDeclarationOperation operation)
        {
            CheckCancellation();
            foreach (IVariableDeclaratorOperation declarator in operation.Declarators)
            {
                CheckType(
                    declarator.Symbol.Type,
                    declarator.Syntax.GetLocation(),
                    "local variable type"
                );
            }
            base.VisitVariableDeclaration(operation);
        }

        public override void VisitLocalFunction(ILocalFunctionOperation operation)
        {
            CheckCancellation();
            Location location = operation.Syntax.GetLocation();
            CheckType(operation.Symbol.ReturnType, location, "local function return type");
            foreach (IParameterSymbol parameter in operation.Symbol.Parameters)
                CheckType(parameter.Type, location, "local function parameter type");
            foreach (ITypeParameterSymbol typeParameter in operation.Symbol.TypeParameters)
            {
                foreach (ITypeSymbol constraintType in typeParameter.ConstraintTypes)
                    CheckType(constraintType, location, "local function generic constraint");
            }
            base.VisitLocalFunction(operation);
        }

        public override void VisitAnonymousFunction(IAnonymousFunctionOperation operation)
        {
            CheckCancellation();
            Location location = operation.Syntax.GetLocation();
            CheckType(operation.Symbol.ReturnType, location, "lambda return type");
            foreach (IParameterSymbol parameter in operation.Symbol.Parameters)
                CheckType(parameter.Type, location, "lambda parameter type");
            base.VisitAnonymousFunction(operation);
        }

        public override void VisitObjectCreation(IObjectCreationOperation operation)
        {
            CheckCancellation();
            Location location = operation.Syntax.GetLocation();
            CheckType(operation.Type, location, "object creation");
            CheckType(operation.Constructor?.ContainingType, location, "object creation");
            base.VisitObjectCreation(operation);
        }

        public override void VisitArrayCreation(IArrayCreationOperation operation)
        {
            CheckCancellation();
            CheckType(operation.Type, operation.Syntax.GetLocation(), "array creation");
            base.VisitArrayCreation(operation);
        }

        public override void VisitDefaultValue(IDefaultValueOperation operation)
        {
            CheckCancellation();
            CheckType(operation.Type, operation.Syntax.GetLocation(), "default value");
            base.VisitDefaultValue(operation);
        }

        public override void VisitTypeOf(ITypeOfOperation operation)
        {
            CheckCancellation();
            CheckType(operation.TypeOperand, operation.Syntax.GetLocation(), "typeof");
            base.VisitTypeOf(operation);
        }

        public override void VisitSizeOf(ISizeOfOperation operation)
        {
            CheckCancellation();
            CheckType(operation.TypeOperand, operation.Syntax.GetLocation(), "sizeof");
            base.VisitSizeOf(operation);
        }

        public override void VisitIsType(IIsTypeOperation operation)
        {
            CheckCancellation();
            CheckType(operation.TypeOperand, operation.Syntax.GetLocation(), "type test");
            base.VisitIsType(operation);
        }

        public override void VisitTypePattern(ITypePatternOperation operation)
        {
            CheckCancellation();
            CheckType(operation.MatchedType, operation.Syntax.GetLocation(), "type pattern");
            base.VisitTypePattern(operation);
        }

        public override void VisitDeclarationPattern(IDeclarationPatternOperation operation)
        {
            CheckCancellation();
            CheckType(
                operation.MatchedType,
                operation.Syntax.GetLocation(),
                "declaration pattern"
            );
            base.VisitDeclarationPattern(operation);
        }

        public override void VisitRecursivePattern(IRecursivePatternOperation operation)
        {
            CheckCancellation();
            CheckType(
                operation.MatchedType,
                operation.Syntax.GetLocation(),
                "recursive pattern"
            );
            base.VisitRecursivePattern(operation);
        }

        public override void VisitConversion(IConversionOperation operation)
        {
            CheckCancellation();
            Location location = operation.Syntax.GetLocation();
            CheckType(operation.OperatorMethod?.ContainingType, location, "conversion operator");
            CheckType(operation.Type, location, "conversion type");
            base.VisitConversion(operation);
        }

        public override void VisitInvocation(IInvocationOperation operation)
        {
            CheckCancellation();
            Location location = operation.Syntax.GetLocation();
            IMethodSymbol method = operation.TargetMethod.ReducedFrom ?? operation.TargetMethod;
            CheckType(method.ContainingType, location, "invocation");
            CheckType(operation.TargetMethod.ContainingType, location, "invocation");
            CheckType(operation.TargetMethod.ReturnType, location, "invocation return type");
            CheckType(operation.Type, location, "invocation");
            foreach (ITypeSymbol typeArgument in operation.TargetMethod.TypeArguments)
                CheckType(typeArgument, location, "generic method argument");
            base.VisitInvocation(operation);
        }

        public override void VisitPropertyReference(IPropertyReferenceOperation operation)
        {
            CheckCancellation();
            Location location = operation.Syntax.GetLocation();
            CheckType(operation.Property.ContainingType, location, "property reference");
            CheckType(operation.Property.Type, location, "property reference");
            CheckType(operation.Type, location, "property reference");
            base.VisitPropertyReference(operation);
        }

        public override void VisitFieldReference(IFieldReferenceOperation operation)
        {
            CheckCancellation();
            Location location = operation.Syntax.GetLocation();
            string referenceKind = operation.Field.IsConst ? "constant reference" : "field reference";
            CheckType(operation.Field.ContainingType, location, referenceKind);
            CheckType(operation.Field.Type, location, referenceKind);
            CheckType(operation.Type, location, referenceKind);
            base.VisitFieldReference(operation);
        }

        public override void VisitEventReference(IEventReferenceOperation operation)
        {
            CheckCancellation();
            Location location = operation.Syntax.GetLocation();
            CheckType(operation.Event.ContainingType, location, "event reference");
            CheckType(operation.Event.Type, location, "event reference");
            CheckType(operation.Type, location, "event reference");
            base.VisitEventReference(operation);
        }

        public override void VisitMethodReference(IMethodReferenceOperation operation)
        {
            CheckCancellation();
            Location location = operation.Syntax.GetLocation();
            IMethodSymbol method = operation.Method.ReducedFrom ?? operation.Method;
            CheckType(method.ContainingType, location, "method reference");
            CheckType(operation.Method.ContainingType, location, "method reference");
            CheckType(operation.Method.ReturnType, location, "method reference");
            foreach (IParameterSymbol parameter in operation.Method.Parameters)
                CheckType(parameter.Type, location, "method reference");
            foreach (ITypeSymbol typeArgument in operation.Method.TypeArguments)
                CheckType(typeArgument, location, "generic method argument");
            CheckType(operation.Type, location, "method reference");
            base.VisitMethodReference(operation);
        }

        public override void VisitDelegateCreation(IDelegateCreationOperation operation)
        {
            CheckCancellation();
            CheckType(operation.Type, operation.Syntax.GetLocation(), "delegate creation");
            base.VisitDelegateCreation(operation);
        }

        public override void VisitNameOf(INameOfOperation operation)
        {
            CheckCancellation();
            Location location = operation.Argument.Syntax.GetLocation();
            bool resolvedSymbol = false;
            SemanticModel? semanticModel = operation.SemanticModel;
            if (semanticModel != null)
            {
                SymbolInfo symbolInfo = semanticModel.GetSymbolInfo(
                    operation.Argument.Syntax,
                    _cancellationToken
                );
                if (symbolInfo.Symbol != null)
                {
                    CheckNameOfSymbol(symbolInfo.Symbol, location);
                    resolvedSymbol = true;
                }
                else if (!symbolInfo.CandidateSymbols.IsEmpty)
                {
                    foreach (ISymbol candidate in symbolInfo.CandidateSymbols)
                        CheckNameOfSymbol(candidate, location);
                    resolvedSymbol = true;
                }
            }
            if (!resolvedSymbol)
                CheckType(operation.Argument.Type, location, "nameof");
            base.VisitNameOf(operation);
        }

        public override void VisitCatchClause(ICatchClauseOperation operation)
        {
            CheckCancellation();
            CheckType(operation.ExceptionType, operation.Syntax.GetLocation(), "catch clause");
            base.VisitCatchClause(operation);
        }

        private void CheckNameOfSymbol(ISymbol symbol, Location location)
        {
            ISymbol target = symbol is IAliasSymbol alias ? alias.Target : symbol;
            switch (target)
            {
                case ITypeSymbol type:
                    CheckType(type, location, "nameof");
                    break;
                case IMethodSymbol method:
                    CheckType(method.ContainingType, location, "nameof");
                    CheckType(method.ReturnType, location, "nameof");
                    foreach (ITypeSymbol typeArgument in method.TypeArguments)
                        CheckType(typeArgument, location, "nameof");
                    break;
                case IPropertySymbol property:
                    CheckType(property.ContainingType, location, "nameof");
                    CheckType(property.Type, location, "nameof");
                    break;
                case IFieldSymbol field:
                    CheckType(field.ContainingType, location, "nameof");
                    CheckType(field.Type, location, "nameof");
                    break;
                case IEventSymbol eventSymbol:
                    CheckType(eventSymbol.ContainingType, location, "nameof");
                    CheckType(eventSymbol.Type, location, "nameof");
                    break;
                case ILocalSymbol local:
                    CheckType(local.Type, location, "nameof");
                    break;
                case IParameterSymbol parameter:
                    CheckType(parameter.Type, location, "nameof");
                    break;
            }
        }

        private void CheckType(ITypeSymbol? type, Location location, string referenceKind)
        {
            if (!IsEnforcedLocation(location))
                return;
            string? forbiddenName = _forbiddenTypes.TryGetForbiddenTypeName(type);
            if (forbiddenName == null)
                return;
            ReportUnique(
                _context.ReportDiagnostic,
                _reported,
                location,
                forbiddenName,
                referenceKind
            );
        }

        private void CheckCancellation() => _cancellationToken.ThrowIfCancellationRequested();
    }
}
