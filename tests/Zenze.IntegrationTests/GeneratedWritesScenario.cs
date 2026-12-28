using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;
using Zenze.Cli;
using Zenze.Queries.Sessions;

namespace Zenze.IntegrationTests;

/// <summary>
/// Generates with the command the code of tables with a unique key and a concurrency column, checks it with <c>--check</c>, then compiles it and runs the upsert, the refusal of a change on a row changed by someone else and the reading one row at a time, the same on every database
/// </summary>
public static class GeneratedWritesScenario
{
    /// <summary>
    /// Holds the program compiled with the generated code: it throws at the first result different from the expected one
    /// </summary>
    private const string RUNNER = """
        using System;
        using System.Collections.Generic;
        using System.Diagnostics;
        using System.Linq;
        using System.Threading;
        using System.Threading.Tasks;
        using Writes.Data.Crudders;
        using Writes.Data.Entities;
        using Zenze.Ado;
        using Zenze.Orm;
        using Zenze.Queries.Clauses;
        using Zenze.Queries.Modifiers;
        using Zenze.Queries.Sessions;
        using Zenze.Queries.Statements;
        using Zenze.Queries.Predicates;

        public static class WritesRunner
        {
            private static void Check(object? expected, object? actual, string what)
            {
                if (!Equals(expected, actual)) throw new InvalidOperationException($"{what}: expected {expected}, actual {actual}");
            }

            private static async Task CheckThrowsAsync<TException>(Func<Task> action, string what) where TException : Exception
            {
                try
                {
                    await action();
                }
                catch (TException)
                {
                    return;
                }
                throw new InvalidOperationException($"{what}: no {typeof(TException).Name}");
            }

            private sealed class AfterCommitHook : ICrudderHook
            {
                public Task OnWrittenAsync(CrudderChange change, QuerySession session, CancellationToken cancellationToken) => session.AfterCommitAsync(_ => throw new FormatException(), cancellationToken);
            }

            public static async Task UpsertAsync(QuerySession session, ICrudderHook hook)
            {
                WrItemsCrudder items = new CrudderFactory(session, hooks: [hook]).Create<WrItemsCrudder>();
                WrItems first = new() { Code = "a", Qty = 1, Note = "first", Born = null };
                Check(1, await items.UpsertAsync(first, [items.Table.Code]), "upsert inserts");
                Check(true, first.Id > 0 && first.Doubled == 2 && !first.IsColumnChanged(items.Table.Code), "upsert reads back");

                WrItems same = new() { Id = 999, Code = "a", Qty = 5, Note = "second", Born = new DateOnly(2026, 1, 2) };
                Check(1, await items.UpsertAsync(same, [items.Table.Code], [items.Table.Qty, items.Table.Born]), "upsert updates");
                Check((first.Id, 5, "first", (DateOnly?)new DateOnly(2026, 1, 2), 10), (same.Id, same.Qty, same.Note, same.Born, (same.Doubled as int?).GetValueOrDefault()), "upsert keeps key and columns left out");

                WrItems empty = new() { Code = "a", Qty = 6, Note = null, Born = null };
                await items.UpsertAsync(empty, [items.Table.Code]);
                Check(true, empty.Note == null && empty.Born == null && empty.Qty == 6, "upsert writes NULL");

                WrItems generated = new() { Code = "b", Qty = 7 };
                Check(1, await items.UpsertAsync(generated), "upsert without key inserts");
                Check(true, generated.Id > 0 && generated.Id != first.Id, "upsert generates the key");
                Check(2L, await items.CountAsync(), "rows");
                await CheckThrowsAsync<InvalidOperationException>(() => items.UpsertAsync(new WrItems { Code = "a" }, [items.Table.Code]), "upsert without columns");
                await CheckThrowsAsync<ArgumentException>(() => items.UpsertAsync(first, []), "upsert without keys");

                List<WrItems> many = [.. Enumerable.Range(0, 300).Select(i => new WrItems { Code = i == 0 ? "a" : "n" + i, Qty = i, Born = i % 2 == 0 ? null : new DateOnly(2026, 1, 1) })];
                Check(300, await items.BulkUpsertAsync(many, [items.Table.Code]), "bulk upsert");
                Check(301L, await items.CountAsync(), "rows after the bulk upsert");
                Check(0, (await items.SelectWhereAsync(items.Table.Code.EqualTo("a"))).Single().Qty, "bulk upsert updates");
                Check(2, await items.BulkUpsertAsync([new WrItems { Code = "c", Qty = 1 }, new WrItems { Code = "d", Qty = 1 }]), "bulk upsert without keys inserts");
                await items.DeleteWhereAsync(new PredicateCollection().AddComparison(items.Table.Code, ["c", "d"], Operator.In));

                WrDocsCrudder docs = new CrudderFactory(session).Create<WrDocsCrudder>();
                await CheckThrowsAsync<NotSupportedException>(() => docs.UpsertAsync(new WrDocs { Id = 1, Name = "x" }), "upsert with a version");

                //una chiave con un default non impostata la genera il database, e una chiave NULL non trova righe
                WrTokensCrudder tokens = new CrudderFactory(session).Create<WrTokensCrudder>();
                WrTokens token = new() { Name = "a" };
                await tokens.UpsertAsync(token);
                Check("made", (await tokens.SelectAllAsync()).Single().Id, "key from the default");

                //MySQL non può dire quale chiave non numerica ha generato, quindi non rilegge la riga
                if (session.Provider != DatabaseProvider.MySql)
                {
                    Check(("made", "k"), (token.Id, token.Kind), "key from the default read back");
                }
                await tokens.DeleteAllAsync();
                await tokens.BulkUpsertAsync([new WrTokens { Name = "b" }]);
                Check("made", (await tokens.SelectAllAsync()).Single().Id, "bulk key from the default");
                await tokens.DeleteAllAsync();
                WrTokens withoutCode = new() { Id = "n", Code = null, Name = "c" };
                await tokens.UpsertAsync(withoutCode, [tokens.Table.Code]);
                Check("k", withoutCode.Kind, "NULL key read back");

                //il conflitto su un'altra chiave univoca è un errore, tranne dove il database aggiorna la riga di qualsiasi chiave
                if (session.Provider is not (DatabaseProvider.MariaDb or DatabaseProvider.MySql))
                {
                    WrTokens other = new() { Id = "other", Code = "c1", Name = "other" };
                    await tokens.InsertAsync(other);
                    await CheckThrowsAsync<Exception>(() => tokens.UpsertAsync(new WrTokens { Id = "new", Code = "c1", Name = "wrong" }), "conflict on another key");
                    await tokens.RefreshAsync(other);
                    Check("other", other.Name, "other row left as it was");
                }
                //una chiave che vale quanto il default, o vuota per scelta, resta la chiave della riga anche dopo averla scritta e riletta
                WrPartsCrudder parts = new CrudderFactory(session).Create<WrPartsCrudder>();
                WrParts part = new() { Id = 1, Rev = 0, Note = "a" };
                await parts.UpsertAsync(part);
                part.Note = "b";
                await parts.UpsertAsync(part);
                part = (await parts.SelectAllAsync()).Single();
                part.Note = "c";
                await parts.UpsertAsync(part);
                part.Note = "d";
                await parts.BulkUpsertAsync([part]);
                Check("d", (await parts.SelectAllAsync()).Single().Note, "key equal to the default");
                await tokens.DeleteAllAsync();
                WrTokens blank = new() { Id = "", Name = "a" };
                await tokens.UpsertAsync(blank);
                blank.Name = "b";
                await tokens.UpsertAsync(blank);
                Check("b", (await tokens.SelectAllAsync()).Single().Name, "empty key chosen");

                //una chiave con una parte NULL non trova righe, ma le altre parti si scrivono; SQL Server confronta anche i NULL e rifiuta la riga
                if (session.Provider != DatabaseProvider.SqlServer)
                {
                    WrNullsCrudder nulls = new CrudderFactory(session).Create<WrNullsCrudder>();
                    WrNulls withNull = new() { A = 7, B = null, Name = "a" };
                    await nulls.InsertAsync(withNull);
                    withNull.Name = "b";
                    await nulls.UpsertAsync(withNull, [nulls.Table.A, nulls.Table.B]);
                    Check("7a,7b", string.Join(",", (await nulls.SelectAllAsync()).Select(row => $"{row.A}{row.Name}")), "key with a NULL part");
                }
                WrPairsCrudder pairs = new CrudderFactory(session).Create<WrPairsCrudder>();
                foreach (string note in new[] { "x", "y" })
                {
                    WrPairs pair = new() { LeftId = 1, RightId = 2, Note = note };
                    Check(1, await pairs.UpsertAsync(pair), "upsert by composite key");
                }
                Check("y", (await pairs.SelectAllAsync()).Single().Note, "upsert by composite key updates");
            }

            private sealed class CountingHook : ICrudderHook
            {
                public int Count { get; private set; }

                public List<object?> OldValues { get; } = [];

                public Task OnWrittenAsync(CrudderChange change, QuerySession session, CancellationToken cancellationToken)
                {
                    Count++;
                    OldValues.AddRange(change.Changes.Select(column => column.OldValue));
                    return Task.CompletedTask;
                }
            }

            private sealed class BatchCounter(IDbSession session) : DbSessionDecoratorBase(session)
            {
                public int Commands { get; private set; }

                public override Task<DbBatchReader> GetBatchReaderAsync(IReadOnlyList<(string Sql, IReadOnlyDictionary<string, object?>? Parameters)> commands, BatchOptions? options = null, CancellationToken cancellationToken = default)
                {
                    Commands += commands.Count;
                    return base.GetBatchReaderAsync(commands, options, cancellationToken);
                }
            }

            public static async Task MultiRowAsync(QuerySession session, ICrudderHook hook)
            {
                //scrivo e cancello molte righe con meno giri, e il risultato è quello di una riga per volta
                WrPairsCrudder pairs = new CrudderFactory(session).Create<WrPairsCrudder>();
                List<WrPairs> many = [.. Enumerable.Range(0, 40).Select(i => new WrPairs { LeftId = 100 + i / 4, RightId = i % 4, Note = "n" + i })];
                Check(40, await pairs.InsertManyAsync(many), "multi-row insert");
                Check(40, (await pairs.SelectAllAsync()).Count(pair => pair.LeftId >= 100), "rows of the multi-row insert");
                await CheckThrowsAsync<Exception>(() => pairs.InsertManyAsync([new WrPairs { LeftId = 200, RightId = 1, Note = "a" }, new WrPairs { LeftId = 100, RightId = 0, Note = "again" }]), "multi-row insert of a row that exists");
                Check(0, (await pairs.SelectAllAsync()).Count(pair => pair.LeftId >= 200), "insert undone");

                //le modifiche vanno in batch, con gli hook solo per le righe aggiornate, e un'entità ripetuta si scrive una volta
                CountingHook updating = new();
                BatchCounter updates = new(session);
                WrPairsCrudder updated = new CrudderFactory(new QuerySession(updates, session.Dialect), hooks: [updating]).Create<WrPairsCrudder>();
                List<WrPairs> read = [.. (await pairs.SelectAllAsync()).Where(pair => pair.LeftId >= 100)];
                string oldNotes = string.Join(",", read.Skip(1).Select(pair => pair.Note));
                foreach (WrPairs pair in read.Skip(1))
                {
                    pair.Note = "u" + pair.Note;
                }
                WrPairs missing = new() { LeftId = 300, RightId = 0, Note = "x" };
                Check(39, await updated.UpdateManyAsync([.. read, read[1], missing]), "update in a batch");
                Check(39, updating.Count, "hooks of the updated rows");
                Check(oldNotes, string.Join(",", updating.OldValues), "old values in the order of the entities");
                Check((false, true), (read[1].IsColumnChanged(pairs.Table.Note), missing.IsColumnChanged(pairs.Table.Note)), "entities after the update");
                Check(39, (await pairs.SelectAllAsync()).Count(pair => pair.LeftId >= 100 && pair.Note?.StartsWith('u') == true), "rows of the update");
                Check(!session.CanBatch ? 0 : session.Dialect.GetAffectedRowsSql() == null ? 40 : 80, updates.Commands, "updates sent in a batch");

                //dove il database cambia delle colonne la riga si rilegge nello stesso batch, anche oltre il blocco di 500
                WrItemsCrudder items = new CrudderFactory(session).Create<WrItemsCrudder>();
                List<WrItems> stored = [.. Enumerable.Range(0, 600).Select(i => new WrItems { Code = "u" + i, Qty = i })];
                await items.InsertManyAsync(stored);
                await items.DeleteWhereAsync(items.Table.Code.EqualTo("u1"));
                foreach (WrItems item in stored)
                {
                    item.Qty += 1000;
                }
                Check(599, await items.UpdateManyAsync(stored), "update with the reading of the rows");
                Check(true, stored.Where((_, i) => i != 1).All(item => Convert.ToInt32(item.Doubled) == item.Qty * 2 && !item.IsColumnChanged(items.Table.Qty)), "rows read back");
                Check((2, true), (Convert.ToInt32(stored[1].Doubled), stored[1].IsColumnChanged(items.Table.Qty)), "row not found left as it was");

                //un errore a metà del batch annulla tutto e le entità tornano come prima
                stored[0].Qty = 1;
                stored[2].Code = stored[3].Code;
                stored[4].Qty = 1;
                await CheckThrowsAsync<Exception>(() => items.UpdateManyAsync(stored), "update with a duplicate key");
                Check((1000, true, true), ((await items.SelectWhereAsync(items.Table.Code.EqualTo("u0"))).Single().Qty, stored[0].IsColumnChanged(items.Table.Qty), stored[4].IsColumnChanged(items.Table.Qty)), "update undone");
                await items.DeleteManyAsync(stored);

                //lo stesso senza rilettura, con una chiave esterna che non c'è
                WrTreeCrudder branches = new CrudderFactory(session).Create<WrTreeCrudder>();
                List<WrTree> leaves = [new WrTree { Id = 11 }, new WrTree { Id = 12 }, new WrTree { Id = 13 }];
                await branches.InsertManyAsync(leaves);
                leaves[0].ParentId = 13;
                leaves[1].ParentId = 999;
                leaves[2].ParentId = 11;
                await CheckThrowsAsync<Exception>(() => branches.UpdateManyAsync(leaves), "update with a missing parent");
                Check(0, (await branches.SelectAllAsync()).Count(row => row.ParentId != null), "updates undone");
                await branches.DeleteManyAsync(leaves);

                //con gli hook la cancellazione li fa girare solo per le righe che c'erano
                CountingHook counting = new();
                WrPairsCrudder hooked = new CrudderFactory(session, hooks: [counting]).Create<WrPairsCrudder>();
                Check(20, await hooked.DeleteManyAsync(many.Take(20)), "multi-row delete with hooks");
                Check(20, counting.Count, "hooks of the batch");
                Check(5, await hooked.DeleteManyAsync(many.Take(25)), "multi-row delete with missing rows");
                Check(25, counting.Count, "hooks of the rows that existed");

                //senza hook, con una riga ripetuta, che si cancella una volta sola
                Check(15, await pairs.DeleteManyAsync(many.Skip(25).Concat(many.Skip(30))), "delete with repeated rows");
                Check(0, (await pairs.SelectAllAsync()).Count(pair => pair.LeftId >= 100), "rows left");

                //i DELETE vanno in batch dove il driver li esegue, uno per riga
                BatchCounter counter = new(session);
                WrPairsCrudder batched = new CrudderFactory(new QuerySession(counter, session.Dialect)).Create<WrPairsCrudder>();
                //rileggo le stesse chiavi in entità nuove, perché quelle inserite non hanno più colonne modificate
                await pairs.InsertManyAsync(many.Select(pair => new WrPairs { LeftId = pair.LeftId, RightId = pair.RightId, Note = pair.Note }));
                Check(40, await batched.DeleteManyAsync(many), "delete in a batch");
                Check(!session.CanBatch ? 0 : session.Dialect.GetAffectedRowsSql() == null ? 40 : 80, counter.Commands, "statements sent in a batch");

                //una riga figlia prima del padre si cancella come con un comando alla volta, anche con la cascata sulla stessa tabella
                WrTreeCrudder tree = new CrudderFactory(session).Create<WrTreeCrudder>();
                WrTree root = new() { Id = 1 };
                WrTree child = new() { Id = 2, ParentId = 1 };
                await tree.InsertAsync(root);
                await tree.InsertAsync(child);
                Check(2, await tree.DeleteManyAsync([child, root]), "delete of a child and its parent");
                WrCascadeCrudder cascade = new CrudderFactory(session).Create<WrCascadeCrudder>();
                await cascade.InsertAsync(new WrCascade { Id = 1 });
                await cascade.InsertAsync(new WrCascade { Id = 2, ParentId = 1 });
                Check(2, await cascade.DeleteManyAsync([new WrCascade { Id = 2 }, new WrCascade { Id = 1 }]), "delete with a cascade on the same table");

                //anche le chiavi di testo vanno nel batch
                WrTokensCrudder tokens = new CrudderFactory(session).Create<WrTokensCrudder>();
                List<WrTokens> named = [new WrTokens { Id = "m1", Code = "mc1", Kind = "k", Name = "a" }, new WrTokens { Id = "m2", Code = "mc2", Kind = "k", Name = "b" }, new WrTokens { Id = "m3", Code = "mc3", Kind = "k", Name = "c" }];
                Check(3, await tokens.InsertManyAsync(named), "insert with text keys");
                Check(3, await tokens.DeleteManyAsync(named), "delete with text keys");
            }

            public static async Task ConcurrencyAsync(QuerySession session, ICrudderHook hook)
            {
                WrDocsCrudder docs = new CrudderFactory(session, hooks: [hook]).Create<WrDocsCrudder>();
                await docs.InsertAsync(new WrDocs { Id = 1, Name = "a" });
                WrDocs mine = await docs.SelectByPrimaryKeyAsync(1) ?? throw new InvalidOperationException("no row");
                WrDocs theirs = await docs.SelectByPrimaryKeyAsync(1) ?? throw new InvalidOperationException("no row");
                theirs.Name = "theirs";
                Check(1, await docs.UpdateAsync(theirs), "first update");
                Check(2, theirs.Version, "version incremented");
                theirs.Name = "again";
                Check(1, await docs.UpdateAsync(theirs), "second update of the same entity");

                mine.Name = "mine";
                await CheckThrowsAsync<ConcurrencyException>(() => docs.UpdateAsync(mine), "update of an old row");
                await CheckThrowsAsync<ConcurrencyException>(() => docs.UpdateManyAsync([mine]), "update of old rows");
                await CheckThrowsAsync<ConcurrencyException>(() => docs.DeleteAsync(mine), "delete of an old row");
                Check(("again", 3), ((await docs.SelectAllAsync()).Single().Name, (await docs.SelectAllAsync()).Single().Version), "row left as it was");
                Check(true, mine.IsColumnChanged(docs.Table.Name), "changes kept");

                WrDocs form = new() { Id = 1, Version = 3, Name = "form" };
                Check(1, await docs.UpdateAsync(form), "update with the version of a form");
                Check(4, form.Version, "version of the form incremented");
                await docs.RefreshAsync(mine);
                mine.Name = "mine";
                Check(1, await docs.UpdateAsync(mine), "update after the refresh");
                Check(1, await docs.DeleteAsync(mine), "delete");
                await CheckThrowsAsync<ConcurrencyException>(() => docs.DeleteAsync(mine), "delete of a row that is gone");
            }

            public static async Task RollbackAsync(QuerySession session, ICrudderHook hook)
            {
                WrDocsCrudder docs = new CrudderFactory(session).Create<WrDocsCrudder>();
                await docs.BulkInsertAsync([new WrDocs { Id = 11, Name = "a" }, new WrDocs { Id = 12, Name = "b" }]);
                List<WrDocs> mine = await docs.SelectAllAsync();
                WrDocs theirs = (await docs.SelectAllAsync())[1];
                theirs.Name = "theirs";
                await docs.UpdateAsync(theirs);

                //dopo l'annullamento le entity tornano come prima, quindi si può ripetere
                mine[0].Name = "mine 1";
                mine[1].Name = "mine 2";
                await CheckThrowsAsync<ConcurrencyException>(() => docs.UpdateManyAsync(mine), "update of rows, one changed");
                Check((1, true, "a"), (mine[0].Version, mine[0].IsColumnChanged(docs.Table.Name), mine[0].GetOriginalValue(docs.Table.Name) as string), "entity put back");
                await docs.RefreshAsync(mine[1]);
                mine[1].Name = "mine 2";
                Check(2, await docs.UpdateManyAsync(mine), "update repeated");
                Check("mine 1,mine 2", string.Join(",", (await docs.SelectAllAsync()).Select(doc => doc.Name)), "rows after the repeated update");

                WrDocsCrudder failing = new CrudderFactory(session, hooks: [hook]).Create<WrDocsCrudder>();
                mine[0].Name = "hook";
                await CheckThrowsAsync<InvalidOperationException>(() => failing.UpdateAsync(mine[0]), "failing hook");
                Check(1, await docs.UpdateAsync(mine[0]), "update after the failing hook");

                WrItemsCrudder items = new CrudderFactory(session, hooks: [hook]).Create<WrItemsCrudder>();
                List<WrItems> many = [new WrItems { Code = "r1", Qty = 1 }, new WrItems { Code = "r2", Qty = 2 }];
                await CheckThrowsAsync<InvalidOperationException>(() => items.InsertManyAsync(many), "failing hook of more inserts");
                Check((0L, true), (Convert.ToInt64(many[0].Id), many[0].IsColumnChanged(items.Table.Code)), "inserted entity put back");
                WrItemsCrudder plain = new CrudderFactory(session).Create<WrItemsCrudder>();
                Check(2, await plain.InsertManyAsync(many), "inserts repeated");
                await plain.DeleteManyAsync(many);

                //un'azione dopo il commit che fallisce non riporta indietro le entity, perché i dati sono confermati
                WrDocsCrudder failingAfter = new CrudderFactory(session, hooks: [new AfterCommitHook()]).Create<WrDocsCrudder>();
                mine[0].Name = "after";
                await CheckThrowsAsync<FormatException>(() => failingAfter.UpdateAsync(mine[0]), "failing action after the commit");
                Check(false, mine[0].IsColumnChanged(docs.Table.Name), "entity written");
                mine[0].Name = "after 2";
                Check(1, await docs.UpdateAsync(mine[0]), "update after the failing action");

                //un commit nel ciclo è rifiutato e la transazione resta utilizzabile
                await session.BeginTransactionAsync();
                mine[0].Name = "committed";
                await docs.UpdateAsync(mine[0]);
                await foreach (WrDocs _ in docs.SelectStreamingAllAsync())
                {
                    await CheckThrowsAsync<InvalidOperationException>(() => session.CommitTransactionAsync(), "commit in the loop");
                    await CheckThrowsAsync<InvalidOperationException>(() => session.RollbackTransactionAsync(), "rollback in the loop");
                    Check(true, session.InTransaction, "transaction still open");
                }
                await session.CommitTransactionAsync();
                Check("committed", (await docs.SelectByPrimaryKeyAsync(11))?.Name, "commit after the loop");
            }

            public static async Task StreamAsync(QuerySession session, ICrudderHook hook)
            {
                WrItemsCrudder items = new CrudderFactory(session).Create<WrItemsCrudder>();
                List<string> codes = [];
                await foreach (WrItems item in items.SelectStreamingAllAsync(limit: 3, offset: 1))
                {
                    codes.Add(item.Code);
                    Check(false, item.IsColumnChanged(items.Table.Code), "entity as read");
                    await CheckThrowsAsync<InvalidOperationException>(() => items.CountAsync(), "second command in the loop");
                }
                Check(string.Join(",", (await items.SelectAllAsync(limit: 3, offset: 1)).Select(item => item.Code)), string.Join(",", codes), "rows one at a time");

                IAsyncEnumerable<WrItems> filtered = items.SelectStreamingWhereAsync(items.Table.Qty.GreaterThan(290));
                for (int i = 0; i < 2; i++)
                {
                    int count = 0;
                    await foreach (WrItems _ in filtered) count++;
                    Check(9, count, "filtered rows");
                }

                //milioni di righe: fermarsi alla prima non deve leggere le altre
                const string many = "SELECT a.qty FROM wr_items a CROSS JOIN wr_items b CROSS JOIN wr_items c CROSS JOIN (SELECT id FROM wr_items WHERE qty < 20) d";
                Stopwatch watch = Stopwatch.StartNew();
                for (int i = 0; i < 5; i++)
                {
                    await foreach (int _ in session.GetRowsStreamingAsync<int>(many)) break;
                    Check(301L, await items.CountAsync(), "command after the loop");
                }
                await CheckThrowsAsync<FormatException>(async () =>
                {
                    await foreach (int _ in session.GetRowsStreamingAsync<int>(many, _ => throw new FormatException()))
                    {
                    }
                }, "error reading a row");
                Check(301L, await items.CountAsync(), "command after the error reading a row");
                Check(true, watch.Elapsed < TimeSpan.FromSeconds(15), $"loop left early in {watch.Elapsed}");

                await session.RunInTransactionAsync(async ct =>
                {
                    await foreach (int _ in session.GetRowsStreamingAsync(new SelectQuery().Select(items.Table.Qty).From(items.Table), reader => reader.GetInt32(0), ct)) break;
                    Check(301L, await items.CountAsync(ct), "transaction after the loop");
                });
                await CheckThrowsAsync<FormatException>(async () =>
                {
                    await foreach (int _ in session.GetRowsStreamingAsync<int>("SELECT qty FROM wr_items")) throw new FormatException();
                }, "error in the loop");
                Check(301L, await items.CountAsync(), "command after the error");
            }
        }
        """;

    /// <summary>
    /// Holds the program for the table whose version the database changes by itself, compiled with the other where there is one
    /// </summary>
    private const string AUTOMATIC_RUNNER = """
        using System;
        using System.Threading.Tasks;
        using Writes.Data.Crudders;
        using Writes.Data.Entities;
        using Zenze.Orm;
        using Zenze.Queries.Clauses;
        using Zenze.Queries.Modifiers;
        using Zenze.Queries.Sessions;
        using Zenze.Queries.Statements;

        public static class AutomaticRunner
        {
            public static async Task<string> RunAsync(QuerySession session)
            {
                WrAutoCrudder rows = new CrudderFactory(session).Create<WrAutoCrudder>();
                WrAuto mine = new() { Id = 1, Name = "a" };
                int inserted = await rows.InsertAsync(mine);
                WrAuto form = new() { Id = 1, Stamp = mine.Stamp, Name = "form" };
                int updated = await rows.UpdateAsync(form);
                mine.Name = "mine";
                string error = "none";
                try
                {
                    await rows.UpdateAsync(mine);
                }
                catch (ConcurrencyException exception)
                {
                    error = ReferenceEquals(exception.Entity, mine) ? "refused" : "wrong entity";
                }
                try
                {
                    await rows.DeleteAsync(mine);
                }
                catch (ConcurrencyException)
                {
                    error += " twice";
                }
                form.Name = "form2";
                updated += await rows.UpdateAsync(form);
                WrAuto upserted = new() { Id = 1, Name = "upsert" };
                await rows.UpsertAsync(upserted);
                WrAuto stale = await rows.SelectByPrimaryKeyAsync(1) ?? throw new InvalidOperationException("no row");
                upserted.MarkAllColumnsChanged();
                upserted.Name = "upsert2";
                await rows.UpsertAsync(upserted);
                stale.Name = "stale";
                try
                {
                    await rows.UpdateAsync(stale);
                    error += " not after the upsert";
                }
                catch (ConcurrencyException)
                {
                    error += " thrice";
                }
                upserted.Name = "last";
                updated += await rows.UpdateAsync(upserted);
                string name = (await rows.SelectByPrimaryKeyAsync(1))?.Name ?? "";
                return $"{inserted} {updated} {error} {name} {await rows.DeleteAsync(upserted)}";
            }
        }
        """;

    /// <summary>
    /// Creates the tables, generates, checks and compiles the code, and runs it
    /// </summary>
    /// <param name="session">The session on a database without other tables</param>
    /// <param name="provider">The provider of the command line</param>
    /// <param name="connectionString">The connection string</param>
    /// <param name="identity">The type and the attributes of an auto-increment primary key</param>
    /// <param name="doubled">The type and the expression of a generated column with the double of qty</param>
    /// <param name="stamp">The type and the attributes of a column the database changes at every update, or null where there is none</param>
    /// <param name="triggerSql">The statement that creates a trigger on the table with that column, or null for none</param>
    /// <returns>The task</returns>
    public static async Task RunAsync(QuerySession session, string provider, string connectionString, string identity, string doubled, string? stamp = null, string? triggerSql = null)
    {
        if (stamp != null) await session.ExecuteAsync($"CREATE TABLE wr_auto (id INT NOT NULL PRIMARY KEY, name VARCHAR(50) NOT NULL, touched INT NULL, stamp {stamp})");
        if (triggerSql != null) await session.ExecuteAsync(triggerSql);
        await session.ExecuteAsync($"CREATE TABLE wr_items (id {identity}, code VARCHAR(20) NOT NULL UNIQUE, qty INT NOT NULL, note VARCHAR(50) NULL, born DATE NULL, doubled {doubled})");
        await session.ExecuteAsync("CREATE TABLE wr_docs (id INT NOT NULL PRIMARY KEY, name VARCHAR(50) NOT NULL, version INT NOT NULL DEFAULT 1)");
        await session.ExecuteAsync("CREATE TABLE wr_pairs (left_id INT NOT NULL, right_id INT NOT NULL, note VARCHAR(50) NULL, PRIMARY KEY (left_id, right_id))");
        await session.ExecuteAsync("CREATE TABLE wr_tokens (id VARCHAR(20) NOT NULL DEFAULT 'made' PRIMARY KEY, code VARCHAR(20) NULL UNIQUE, kind VARCHAR(20) NOT NULL DEFAULT 'k', name VARCHAR(20) NOT NULL)");
        await session.ExecuteAsync($"CREATE TABLE wr_nulls (id {identity}, a INT NOT NULL DEFAULT 0, b INT NULL, name VARCHAR(20) NOT NULL, UNIQUE (a, b))");
        await session.ExecuteAsync("CREATE TABLE wr_parts (id INT NOT NULL, rev INT NOT NULL DEFAULT 0, note VARCHAR(20) NULL, PRIMARY KEY (id, rev))");
        await session.ExecuteAsync("CREATE TABLE wr_tree (id INT NOT NULL PRIMARY KEY, parent_id INT NULL, FOREIGN KEY (parent_id) REFERENCES wr_tree (id))");
        //sql server non permette una cascata sulla stessa tabella
        await session.ExecuteAsync("CREATE TABLE wr_cascade (id INT NOT NULL PRIMARY KEY, parent_id INT NULL, FOREIGN KEY (parent_id) REFERENCES wr_cascade (id)" + (provider == "sqlserver" ? ")" : " ON DELETE CASCADE)"));
        string directory = Directory.CreateTempSubdirectory("zenze-writes-").FullName;
        ScaffoldArguments Parse(params string[] options) => ScaffoldArguments.Parse(["scaffold", "--provider", provider, "--output", directory, "--namespace", "Writes.Data", .. options], connectionString);
        try
        {
            //il controllo fallisce senza scrivere finché manca il codice, poi lo trova aggiornato anche con le righe di Windows, e nota un file cambiato e uno di troppo
            string[] options = ["--concurrency-column", "version", .. stamp == null || provider == "sqlserver" ? Array.Empty<string>() : ["--concurrency-column", "wr_auto.stamp"]];
            Assert.Equal(1, await ScaffoldRunner.RunAsync(Parse([.. options, "--check"]), new StringWriter()));
            Assert.Empty(Directory.EnumerateFileSystemEntries(directory));
            Assert.Equal(0, await ScaffoldRunner.RunAsync(Parse(options), new StringWriter()));
            string map = Path.Combine(directory, "TableMaps", "WrDocsTableMap.g.cs");
            string code = await File.ReadAllTextAsync(map);
            Assert.Contains("\"version\", isSetOnInsert: true, isConcurrencyToken: true", code);
            await File.WriteAllTextAsync(map, code.ReplaceLineEndings("\r\n"));
            Assert.Equal(0, await ScaffoldRunner.RunAsync(Parse([.. options, "--check"]), new StringWriter()));
            await File.WriteAllTextAsync(Path.Combine(directory, "TableMaps", "OldTableMap.g.cs"), "");
            StringWriter output = new();
            Assert.Equal(1, await ScaffoldRunner.RunAsync(Parse("--check"), output));
            Assert.Contains("to write TableMaps/WrDocsTableMap.g.cs", output.ToString());
            Assert.Contains("to delete TableMaps/OldTableMap.g.cs", output.ToString());
            File.Delete(Path.Combine(directory, "TableMaps", "OldTableMap.g.cs"));
            foreach (string column in new[] { "name", "wr_docs.id", "wr_docs.missing", "wr_items.doubled" })
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => ScaffoldRunner.RunAsync(Parse("--concurrency-column", column), new StringWriter()));
            }

            Assembly generated = GeneratedCode.Compile(directory, stamp == null ? [RUNNER] : [RUNNER, AUTOMATIC_RUNNER]);
            if (stamp != null)
            {
                MethodInfo run = generated.GetType("AutomaticRunner")?.GetMethod("RunAsync") ?? throw new InvalidOperationException("The runner was not compiled");
                Assert.Equal("1 3 refused twice thrice last 1", await (Task<string>)(run.Invoke(null, [session]) ?? throw new InvalidOperationException("The runner returned nothing")));
            }
            Type runner = generated.GetType("WritesRunner") ?? throw new InvalidOperationException("The runner was not compiled");
            RecordingHook hook = new();
            foreach (string method in new[] { "UpsertAsync", "MultiRowAsync", "ConcurrencyAsync", "StreamAsync" })
            {
                MethodInfo run = runner.GetMethod(method) ?? throw new InvalidOperationException($"The runner has no {method}");
                await (Task)(run.Invoke(null, [session, hook]) ?? throw new InvalidOperationException("The runner returned nothing"));
            }

            MethodInfo rollback = runner.GetMethod("RollbackAsync") ?? throw new InvalidOperationException("The runner has no RollbackAsync");
            await (Task)(rollback.Invoke(null, [session, new RecordingHook { Fails = true }]) ?? throw new InvalidOperationException("The runner returned nothing"));

            //gli hook vedono gli upsert e le sole scritture riuscite sulle righe con la versione
            Assert.Equal("Upsert Upsert Upsert Insert Insert Update Update Update Update Delete", string.Join(" ", hook.Changes.Select(change => change.Action)));
            Assert.Equal(new[] { "code", "qty", "note", "born" }, hook.Changes[0].Changes.Select(change => change.Column.Name));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
