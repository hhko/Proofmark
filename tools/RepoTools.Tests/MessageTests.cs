using RepoTools.Core;

namespace RepoTools.Tests;

[TestClass]
public sealed class MessageTests
{
    [TestMethod]
    public void LanguageFilesHaveTheSameKeysAndPlaceholders()
    {
        var en = Msg.Load("en");
        foreach (var language in Msg.Languages.Where(l => l != Msg.Default))
            Assert.IsEmpty(Msg.Problems(en, language, Msg.Load(language)));
    }

    [TestMethod]
    public void EveryRuleHasDescriptionsInEveryLanguage()
    {
        foreach (var language in Msg.Languages)
        {
            var messages = Msg.Load(language);
            foreach (var r in Rules.All)
                Assert.IsTrue(messages.ContainsKey("rule." + r.Key), $"{language}.json: rule.{r.Key}");
        }
    }

    [TestMethod]
    public void PlaceholdersFillWithAlignment()
    {
        Assert.AreEqual("refs: 3 problem(s) (", Msg.T("refs.problems", ("problemsCount", 3), ("ignoreMarker", "x"))[..20]);
        Assert.AreEqual("· a                              not there yet", Msg.T("layout.notYet", ("ePath", "a")));
    }

    [TestMethod]
    public void MissingValueIsAToolBug()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => Msg.T("layout.notYet"));
        Assert.ThrowsExactly<InvalidOperationException>(() => Msg.T("no.such.key"));
    }
}
