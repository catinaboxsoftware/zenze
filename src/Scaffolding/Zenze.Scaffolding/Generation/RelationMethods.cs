using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.Json;
using Zenze.Scaffolding.Schema;

namespace Zenze.Scaffolding.Generation;

/// <summary>
/// Generates typed relationship reads from normalized direct and multi-table paths
/// </summary>
internal static class RelationMethods
{
    /// <summary>
    /// Creates the methods that start at one table, joining the tables of a multi-table path from the source row, without duplicate destination rows
    /// </summary>
    /// <param name="table">The source table</param>
    /// <param name="schema">The available models</param>
    /// <param name="options">The generator options</param>
    /// <param name="paths">The normalized relation paths</param>
    /// <returns>The method declarations</returns>
    internal static IReadOnlyList<string> Create(TableSchema table, DatabaseSchema schema, ScaffoldingOptions options, IReadOnlyList<IReadOnlyList<TableRelation>> paths)
    {
        //risolvo i tipi dei modelli e separo le occorrenze delle tabelle dai loro alias sql
        Dictionary<(string Schema, string Name), TableSchema> models = schema.Tables.ToDictionary(model => (SchemaAliasMapping.GetGeneratedName(model.Schema ?? schema.Name, options.SchemaAliases), model.Name));
        TableNames names = new(table, options, schema.Name);
        Dictionary<string, string> methodNames = [];
        List<string> methods = [];
        foreach (IReadOnlyList<TableRelation> path in paths.Where(path => path[0].SourceTable == table.Name && path[0].SourceSchema == SchemaAliasMapping.GetGeneratedName(table.Schema ?? schema.Name, options.SchemaAliases)))
        {
            TableSchema target = models[(path[^1].TargetSchema ?? throw new InvalidOperationException(), path[^1].TargetTable)];
            TableNames targetNames = new(target, options, schema.Name);
            bool isMany = path.Any(step => step.Cardinality is RelationCardinality.OneToMany or RelationCardinality.ManyToMany);
            TableNames firstTargetNames = new(models[(path[0].TargetSchema ?? throw new InvalidOperationException(), path[0].TargetTable)], options, schema.Name);
            bool namesTargetColumns = path[0].Cardinality == RelationCardinality.OneToMany;
            string listPart = isMany ? "List" : "";
            IEnumerable<string> columnParts = path[0].Columns.Select(pair => (namesTargetColumns ? firstTargetNames.Properties[pair[1]] : names.Properties[pair[0]]).TrimStart('@'));
            string methodName = $"GetRelated{targetNames.Entity}{listPart}By{string.Concat(columnParts)}Async";
            string identity = JsonSerializer.Serialize(path.Select(step => new { step.SourceSchema, step.SourceTable, step.TargetSchema, step.TargetTable, step.Columns }));
            if (methodNames.TryGetValue(methodName, out string? previous))
            {
                if (previous == identity)
                {
                    continue;
                }
                throw new InvalidOperationException($"Different relation paths both give the relationship method {methodName} on {names.Crudder}: distinguish their source columns");
            }
            methodNames.Add(methodName, identity);
            string[] parameters = Enumerable.Range(0, path.Count).Select(index => path.Count == 1 ? "relatedTable" : $"relatedTable{index + 1}").ToArray();
            TableNames[] nodeNames = path.Select(step => new TableNames(models[(step.TargetSchema ?? throw new InvalidOperationException(), step.TargetTable)], options, schema.Name)).ToArray();
            string returnType = isMany ? $"List<{targetNames.Entity}>" : $"{targetNames.Entity}?";
            //genero il contratto senza mappe pubbliche e interrompo subito le relazioni con chiavi nulle
            string targetName = SecurityElement.Escape(target.Name).ReplaceLineEndings(" ");
            StringBuilder code = new("\n");
            code.Append("    /// <summary>\n");
            code.Append($"    /// Reads the related rows of <c>{targetName}</c> through the declared relation path\n");
            code.Append("    /// </summary>\n");
            code.Append("    /// <param name=\"entity\">The source entity containing the relationship values</param>\n");
            string returnsText = isMany ? "The distinct related entities" : "The related entity, or null when no row matches";
            if (isMany)
            {
                code.Append("    /// <param name=\"where\">Narrows the related rows, with the conditions built on the table map of the related rows, or null for all of them</param>\n");
                code.Append("    /// <param name=\"orderBy\">Sorts the related rows, with the columns of the table map of the related rows, before their primary key, or null for the primary key only</param>\n");
                code.Append("    /// <param name=\"limit\">The maximum number of related rows, or null for all of them</param>\n");
            }
            code.Append("    /// <param name=\"cancellationToken\">Cancels the operation</param>\n");
            code.Append($"    /// <returns>{returnsText}</returns>\n");
            if (!isMany)
            {
                code.Append("    /// <exception cref=\"InvalidOperationException\">Thrown when a single-valued relation returns multiple rows</exception>\n");
            }
            string asyncPart = isMany ? "" : "async ";
            string manyParameters = isMany ? $"Func<{nodeNames[^1].TableMap}, PredicateCollection>? where = null, Func<{nodeNames[^1].TableMap}, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>>? orderBy = null, long? limit = null, " : "";
            code.Append($"    public {asyncPart}Task<{returnType}> {methodName}({names.Entity} entity, {manyParameters}CancellationToken cancellationToken = default)\n");
            code.Append("    {\n");
            code.Append("        ArgumentNullException.ThrowIfNull(entity);\n");
            string nullable = string.Join(" || ", path[0].Columns.Where(pair => table.Columns.Single(column => column.Name == pair[0]).IsNullable).Select(pair => $"entity.{names.Properties[pair[0]]} is null"));
            if (path.Count == 1 && nullable.Length > 0)
            {
                string emptyResult = isMany ? $"Task.FromResult<{returnType}>([])" : "null";
                code.Append($"        if ({nullable})\n");
                code.Append("        {\n");
                code.Append($"            return {emptyResult};\n");
                code.Append("        }\n");
            }
            //creo alias distinti per ogni occorrenza e risolvo i passaggi cross-schema nel contesto della tappa precedente
            for (int index = 0; index < path.Count; index++)
            {
                string caller = index == 0 ? "Table" : parameters[index - 1];
                string alias = $"related{index + 1}";
                string create = path[index].SourceSchema == path[index].TargetSchema
                    ? $"TableMapFactory.Create<{nodeNames[index].TableMap}>(\"{alias}\", {caller})"
                    : $"TableMapFactory.Create<{nodeNames[index].TableMap}>(\"{alias}\", {JsonSerializer.Serialize(path[index].TargetSchema)}, {caller})";
                code.Append($"        {nodeNames[index].TableMap} {parameters[index]} = {create};\n");
            }
            code.Append($"        {targetNames.Crudder} related = new CrudderFactory(Session, TableMapFactory, Hooks).Create<{targetNames.Crudder}, {targetNames.TableMap}>({parameters[^1]});\n");
            if (path.Count == 1)
            {
                //una chiave esterna diretta si legge con un filtro sulla sola tabella correlata, usando i valori dell'entità in memoria
                code.Append("        PredicateCollection relation = new();\n");
                foreach (string[] pair in path[0].Columns)
                {
                    code.Append($"        relation.AddComparison({parameters[0]}.{nodeNames[0].Properties[pair[1]]}.As<object?>(), Table.{names.Properties[pair[0]]}.GetDbValue(entity.{names.Properties[pair[0]]}));\n");
                }
            }
            else
            {
                //un percorso a più tappe parte dalla riga sorgente, identificata dalla chiave primaria, e la unisce alle tabelle correlate
                code.Append($"        SelectQuery relatedQuery = new SelectQuery().SelectAllColumns({parameters[^1]}).Distinct().From(Table);\n");
                for (int index = 0; index < path.Count; index++)
                {
                    code.Append($"        PredicateCollection join{index + 1} = new();\n");
                    foreach (string[] pair in path[index].Columns)
                    {
                        string left = index == 0 ? $"Table.{names.Properties[pair[0]]}" : $"{parameters[index - 1]}.{nodeNames[index - 1].Properties[pair[0]]}";
                        code.Append($"        join{index + 1}.AddComparison({left}.As<object?>(), {parameters[index]}.{nodeNames[index].Properties[pair[1]]}.As<object?>());\n");
                    }
                    code.Append($"        relatedQuery.InnerJoin({parameters[index]}, join{index + 1});\n");
                }
                code.Append("        PredicateCollection relation = new();\n");
                foreach (string key in table.PrimaryKey)
                {
                    code.Append($"        relation.AddComparison(Table.{names.Properties[key]}.As<object?>(), Table.{names.Properties[key]}.GetDbValue(entity.{names.Properties[key]}));\n");
                }
                if (isMany)
                {
                    code.Append($"        if (where != null)\n        {{\n            relation.AddNested(where({parameters[^1]}));\n        }}\n");
                }
                code.Append("        relatedQuery.Where(relation);\n");
                if (isMany)
                {
                    code.Append($"        foreach ((ISqlExpression column, SortDirection direction) in orderBy?.Invoke({parameters[^1]}) ?? [])\n        {{\n            relatedQuery.OrderBy(column, direction);\n        }}\n");
                }
                foreach (string key in target.PrimaryKey)
                {
                    code.Append($"        relatedQuery.OrderBy({parameters[^1]}.{targetNames.Properties[key]});\n");
                }
            }
            if (isMany && path.Count == 1)
            {
                code.Append("        if (where != null)\n        {\n            relation.AddNested(where(relatedTable));\n        }\n");
            }
            //verifico che una relazione dichiarata singola non nasconda risultati multipli
            if (isMany)
            {
                code.Append(path.Count == 1 ? "        return related.SelectWhereAsync(relation, limit: limit, orderBy: orderBy?.Invoke(relatedTable), cancellationToken: cancellationToken);\n" : "        return related.SelectQueryAsync(relatedQuery.Limit(limit), cancellationToken);\n");
            }
            else
            {
                code.Append(path.Count == 1 ? $"        List<{targetNames.Entity}> rows = await related.SelectWhereAsync(relation, limit: 2, cancellationToken: cancellationToken);\n" : $"        List<{targetNames.Entity}> rows = await related.SelectQueryAsync(relatedQuery.Limit(2), cancellationToken);\n");
                code.Append("        if (rows.Count > 1)\n");
                code.Append("        {\n");
                code.Append("            throw new InvalidOperationException(\"A single-valued relation returned multiple rows\");\n");
                code.Append("        }\n");
                code.Append("        return rows.Count == 0 ? null : rows[0];\n");
            }
            code.Append("    }\n");
            methods.Add(code.ToString());
            //con una relazione uno-a-molti su una colonna sola, non enumerazione, genero anche la lettura per più entità, con una query ogni 1000 valori
            if (path.Count == 1 && path[0].Cardinality == RelationCardinality.OneToMany && path[0].Columns.Count == 1)
            {
                string[] linkPair = path[0].Columns[0];
                ColumnSchema sourceColumn = table.Columns.Single(column => column.Name == linkPair[0]);
                ColumnSchema relatedColumn = target.Columns.Single(column => column.Name == linkPair[1]);
                if (sourceColumn.EnumValues.Count == 0 && relatedColumn.EnumValues.Count == 0)
                {
                    string relatedProperty = targetNames.Properties[linkPair[1]];
                    string keyType = CSharpTypes.GetName(relatedColumn.ClrType) + (relatedColumn.IsNullable ? "?" : "");
                    string sourceFilter = sourceColumn.IsNullable ? $".Where(entity => entity.{names.Properties[linkPair[0]]} is not null)" : "";
                    StringBuilder pluralCode = new("\n");
                    pluralCode.Append("    /// <summary>\n");
                    pluralCode.Append($"    /// Reads the related rows of <c>{SecurityElement.Escape(target.Name).ReplaceLineEndings(" ")}</c> of many entities, with one query for each chunk of distinct values that fits half of the parameters a command can take\n");
                    pluralCode.Append("    /// </summary>\n");
                    pluralCode.Append("    /// <param name=\"entities\">The source entities containing the relationship values</param>\n");
                    pluralCode.Append("    /// <param name=\"where\">Narrows the related rows, with the conditions built on the table map of the related rows, or null for all of them</param>\n");
                    pluralCode.Append("    /// <param name=\"orderBy\">Sorts the related rows of each entity, with the columns of the table map of the related rows, before their primary key, or null for the primary key only</param>\n");
                    pluralCode.Append("    /// <param name=\"cancellationToken\">Cancels the operation</param>\n");
                    pluralCode.Append("    /// <returns>The related entities grouped by the value of the relationship column; an entity without related rows has an empty group. The values are compared as they are read, so two values that only the database considers equal (e.g. for the case or the trailing spaces) are in different groups</returns>\n");
                    pluralCode.Append($"    public async Task<ILookup<{keyType}, {targetNames.Entity}>> {methodName}(IEnumerable<{names.Entity}> entities, Func<{targetNames.TableMap}, PredicateCollection>? where = null, Func<{targetNames.TableMap}, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>>? orderBy = null, CancellationToken cancellationToken = default)\n");
                    pluralCode.Append("    {\n");
                    pluralCode.Append("        ArgumentNullException.ThrowIfNull(entities);\n");
                    pluralCode.Append($"        List<{names.Entity}> sources = [.. entities];\n");
                    pluralCode.Append("        if (sources.Exists(entity => entity is null))\n        {\n            throw new ArgumentException(\"The entities contain a null element\", nameof(entities));\n        }\n");
                    pluralCode.Append($"        {targetNames.TableMap} relatedTable = TableMapFactory.Create<{targetNames.TableMap}>(\"related1\", Table);\n");
                    pluralCode.Append($"        {targetNames.Crudder} related = new CrudderFactory(Session, TableMapFactory, Hooks).Create<{targetNames.Crudder}, {targetNames.TableMap}>(relatedTable);\n");
                    pluralCode.Append($"        List<object?> values = [.. sources{sourceFilter}.Select(entity => entity.{names.Properties[linkPair[0]]}).Distinct().Select(Table.{names.Properties[linkPair[0]]}.GetDbValue)];\n");
                    pluralCode.Append("        IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>? sorting = orderBy?.Invoke(relatedTable);\n");
                    pluralCode.Append($"        List<{targetNames.Entity}> rows = [];\n");
                    pluralCode.Append("        int chunkSize = Math.Max(1, Session.Dialect.MaxParameterCount / 2);\n");
                    pluralCode.Append("        for (int start = 0; start < values.Count; start += chunkSize)\n");
                    pluralCode.Append("        {\n");
                    pluralCode.Append("            PredicateCollection relation = new();\n");
                    pluralCode.Append($"            relation.AddComparison(relatedTable.{relatedProperty}.As<object?>(), values.GetRange(start, Math.Min(chunkSize, values.Count - start)), Operator.In);\n");
                    pluralCode.Append("            if (where != null)\n            {\n                relation.AddNested(where(relatedTable));\n            }\n");
                    pluralCode.Append("            rows.AddRange(await related.SelectWhereAsync(relation, orderBy: sorting, cancellationToken: cancellationToken));\n");
                    pluralCode.Append("        }\n");
                    pluralCode.Append($"        return rows.ToLookup(row => row.{relatedProperty});\n");
                    pluralCode.Append("    }\n");
                    methods.Add(pluralCode.ToString());
                }
            }
        }
        return methods;
    }
}
