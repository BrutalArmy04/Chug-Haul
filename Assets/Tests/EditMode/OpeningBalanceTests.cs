using NUnit.Framework;
using ChugHaul.Core;

namespace ChugHaul.Core.Tests
{
    public class OpeningBalanceTests
    {
        private const float Minute = 60f;

        [Test]
        public void Opening_IsProfitable()
        {
            var config = new EconomyConfig();
            var bot = new OpeningBot(config);

            bot.PlayUntil(10 * Minute);
            int coinsAtTen = bot.Coins;
            bot.PlayUntil(20 * Minute);

            TestContext.WriteLine($"L4 bought at {bot.BoughtAt(4)} s, coins at 10 min: {coinsAtTen}, at 20 min: {bot.Coins}");
            Assert.That(bot.BoughtAt(4), Is.Not.Null.And.LessThan(5 * Minute));
            Assert.That(bot.Repossessions, Is.EqualTo(0));
            Assert.That(bot.Coins, Is.GreaterThan(config.StartingCoins));
        }

        [Test]
        public void Waiting_IsNotBetter()
        {
            var eager = new OpeningBot(new EconomyConfig());
            eager.PlayUntil(20 * Minute);

            var waiting = new OpeningBot(new EconomyConfig());
            waiting.IdleUntil(3 * Minute);
            waiting.PlayUntil(20 * Minute);

            TestContext.WriteLine($"Coins at 20 min: {eager.Coins} from the start, {waiting.Coins} after waiting 3 min");
            Assert.That(eager.Coins, Is.GreaterThan(waiting.Coins));
        }
    }
}
