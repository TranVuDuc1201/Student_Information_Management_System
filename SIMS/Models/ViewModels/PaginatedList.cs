using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace SIMS.Models.ViewModels
{
    public interface IPaginatedList
    {
        int PageIndex { get; }
        int PageSize { get; }
        int TotalCount { get; }
        int TotalPages { get; }
        bool HasPreviousPage { get; }
        bool HasNextPage { get; }
        int FirstItemIndex { get; }
        int LastItemIndex { get; }
    }

    public class PaginatedList<T> : List<T>, IPaginatedList
    {
        public const int DefaultPageSize = 10;

        public int PageIndex { get; }
        public int PageSize { get; }
        public int TotalCount { get; }
        public int TotalPages { get; }

        public bool HasPreviousPage => TotalPages > 0 && PageIndex > 1;
        public bool HasNextPage => TotalPages > 0 && PageIndex < TotalPages;

        public int FirstItemIndex => TotalCount == 0 ? 0 : ((PageIndex - 1) * PageSize) + 1;
        public int LastItemIndex => TotalCount == 0 ? 0 : Math.Min(PageIndex * PageSize, TotalCount);

        public PaginatedList(IEnumerable<T> items, int totalCount, int pageIndex, int pageSize)
        {
            PageSize = pageSize > 0 ? pageSize : DefaultPageSize;
            TotalCount = Math.Max(0, totalCount);
            TotalPages = TotalCount == 0
                ? 0
                : (int)Math.Ceiling(TotalCount / (double)PageSize);

            PageIndex = TotalPages == 0
                ? 1
                : Math.Clamp(pageIndex, 1, TotalPages);

            if (items != null)
            {
                AddRange(items);
            }
        }

        public static PaginatedList<T> Create(IEnumerable<T> source, int pageIndex, int pageSize)
        {
            ArgumentNullException.ThrowIfNull(source);

            var safePageSize = pageSize > 0 ? pageSize : DefaultPageSize;
            var materialized = source as ICollection<T> ?? source.ToList();
            var totalCount = materialized.Count;
            var totalPages = totalCount == 0
                ? 0
                : (int)Math.Ceiling(totalCount / (double)safePageSize);
            var safePageIndex = totalPages == 0
                ? 1
                : Math.Clamp(pageIndex, 1, totalPages);

            var items = totalCount == 0
                ? Enumerable.Empty<T>()
                : materialized.Skip((safePageIndex - 1) * safePageSize).Take(safePageSize);

            return new PaginatedList<T>(items, totalCount, safePageIndex, safePageSize);
        }

        public static async Task<PaginatedList<T>> CreateAsync(
            IQueryable<T> source,
            int pageIndex,
            int pageSize,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(source);

            var safePageSize = pageSize > 0 ? pageSize : DefaultPageSize;
            var totalCount = await source.CountAsync(cancellationToken);
            var totalPages = totalCount == 0
                ? 0
                : (int)Math.Ceiling(totalCount / (double)safePageSize);
            var safePageIndex = totalPages == 0
                ? 1
                : Math.Clamp(pageIndex, 1, totalPages);

            var items = totalCount == 0
                ? new List<T>()
                : await source
                    .Skip((safePageIndex - 1) * safePageSize)
                    .Take(safePageSize)
                    .ToListAsync(cancellationToken);

            return new PaginatedList<T>(items, totalCount, safePageIndex, safePageSize);
        }
    }
}
