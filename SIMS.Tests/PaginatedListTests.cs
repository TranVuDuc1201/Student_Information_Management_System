using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SIMS.Models.ViewModels;
using Xunit;

namespace SIMS.Tests
{
    public class PaginatedListTests
    {
        [Fact]
        public void Create_PageOneOfMultiplePages_HasNoPreviousAndHasNext()
        {
            var items = Enumerable.Range(1, 25).ToList();

            var page = PaginatedList<int>.Create(items, pageIndex: 1, pageSize: 10);

            Assert.Equal(1, page.PageIndex);
            Assert.Equal(10, page.PageSize);
            Assert.Equal(25, page.TotalCount);
            Assert.Equal(3, page.TotalPages);
            Assert.False(page.HasPreviousPage);
            Assert.True(page.HasNextPage);
            Assert.Equal(1, page.FirstItemIndex);
            Assert.Equal(10, page.LastItemIndex);
            Assert.Equal(Enumerable.Range(1, 10), page);
        }

        [Fact]
        public void Create_MiddlePage_HasBothPreviousAndNext()
        {
            var items = Enumerable.Range(1, 25).ToList();

            var page = PaginatedList<int>.Create(items, pageIndex: 2, pageSize: 10);

            Assert.Equal(2, page.PageIndex);
            Assert.True(page.HasPreviousPage);
            Assert.True(page.HasNextPage);
            Assert.Equal(11, page.FirstItemIndex);
            Assert.Equal(20, page.LastItemIndex);
            Assert.Equal(Enumerable.Range(11, 10), page);
        }

        [Fact]
        public void Create_LastPage_HasPreviousAndNoNext()
        {
            var items = Enumerable.Range(1, 25).ToList();

            var page = PaginatedList<int>.Create(items, pageIndex: 3, pageSize: 10);

            Assert.Equal(3, page.PageIndex);
            Assert.True(page.HasPreviousPage);
            Assert.False(page.HasNextPage);
            Assert.Equal(21, page.FirstItemIndex);
            Assert.Equal(25, page.LastItemIndex);
            Assert.Equal(Enumerable.Range(21, 5), page);
        }

        [Fact]
        public void Create_ZeroRecords_ReturnsSafeEmptyMetadata()
        {
            var page = PaginatedList<string>.Create(new List<string>(), pageIndex: 1, pageSize: 10);

            Assert.Empty(page);
            Assert.Equal(0, page.TotalCount);
            Assert.Equal(0, page.TotalPages);
            Assert.Equal(1, page.PageIndex);
            Assert.False(page.HasPreviousPage);
            Assert.False(page.HasNextPage);
            Assert.Equal(0, page.FirstItemIndex);
            Assert.Equal(0, page.LastItemIndex);
        }

        [Fact]
        public void Create_OutOfRangePageIndexAndInvalidPageSize_ClampsSafely()
        {
            var items = Enumerable.Range(1, 25).ToList();

            var negativePage = PaginatedList<int>.Create(items, pageIndex: -5, pageSize: 10);
            Assert.Equal(1, negativePage.PageIndex);
            Assert.Equal(1, negativePage.FirstItemIndex);
            Assert.Equal(10, negativePage.LastItemIndex);

            var overflowPage = PaginatedList<int>.Create(items, pageIndex: 99, pageSize: 10);
            Assert.Equal(3, overflowPage.PageIndex);
            Assert.Equal(21, overflowPage.FirstItemIndex);
            Assert.Equal(25, overflowPage.LastItemIndex);

            var invalidSizePage = PaginatedList<int>.Create(items, pageIndex: 1, pageSize: 0);
            Assert.True(invalidSizePage.PageSize > 0);
            Assert.Equal(25, invalidSizePage.TotalCount);
            Assert.Equal(1, invalidSizePage.FirstItemIndex);
        }

        [Fact]
        public async Task CreateAsync_EfCoreInMemoryQueryable_PaginatesAndImplementsIPaginatedList()
        {
            using var context = TestDbContextFactory.CreateContext();
            for (int i = 1; i <= 15; i++)
            {
                context.Students.Add(TestDbContextFactory.CreateStudent(
                    studentCode: $"BH{i:00000}",
                    fullName: $"Student {i:00}",
                    email: $"student{i}@fpt.edu.vn"));
            }
            await context.SaveChangesAsync();

            var query = context.Students.OrderBy(s => s.StudentCode);
            var page2 = await PaginatedList<SIMS.Models.Entities.Student>.CreateAsync(query, pageIndex: 2, pageSize: 6);

            IPaginatedList paginated = page2;
            Assert.Equal(2, paginated.PageIndex);
            Assert.Equal(6, paginated.PageSize);
            Assert.Equal(15, paginated.TotalCount);
            Assert.Equal(3, paginated.TotalPages);
            Assert.True(paginated.HasPreviousPage);
            Assert.True(paginated.HasNextPage);
            Assert.Equal(7, paginated.FirstItemIndex);
            Assert.Equal(12, paginated.LastItemIndex);
            Assert.Equal(6, page2.Count);
            Assert.Equal("BH00007", page2[0].StudentCode);
            Assert.Equal("BH00012", page2[^1].StudentCode);
        }
    }
}
