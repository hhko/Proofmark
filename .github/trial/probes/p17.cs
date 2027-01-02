using System;
using Fluid;
using Fluid.Filters;
using Fluid.Values;

namespace TrialSpace
{
    internal static class TrialExamples
    {
        private static string H(string text)
        {
            var context = new TemplateContext();
            return MiscFilters.Handleize(StringValue.Create(text), new FilterArguments(), context).AsTask().GetAwaiter().GetResult().ToStringValue(context);
        }

        public static TrialList All()
        {
            var all = new TrialList();
            all.Add(() => H("HelloWorld"), "hello-world", "-hello-world");
            all.Add(() => H("MyProductTitle"), "my-product-title", "my-producttitle");
            all.Add(() => H("helloWorldAgain"), "hello-world-again", "hello-worldagain");
            all.Add(() => H("Title"), "title", "Title");
            return all;
        }
    }
}
