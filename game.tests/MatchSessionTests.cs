using System;
using System.Collections.Generic;
using Samjae.Bots;
using Samjae.Core;
using Samjae.Core.Tests;
using Samjae.Game;
using Xunit;

namespace Samjae.Game.Tests;

public sealed class MatchSessionTests
{
    private static MatchSession Start(params IBot[] bots) => new(Scenario.Standard(3), TestContent.Real, 1, bots);

    [Fact]
    public void Frame_time_becomes_fixed_ticks_whatever_the_frame_rate()
    {
        MatchSession session = Start();
        int ticks = 0;
        for (int frame = 0; frame < 144 * 10; frame++)
        {
            ticks += session.Advance(1.0 / 144);
        }

        Assert.InRange(ticks, 199, 200);
        Assert.Equal(ticks, session.Simulation.Tick);
    }

    [Fact]
    public void The_fraction_between_ticks_grows_with_the_leftover_time()
    {
        MatchSession session = Start();
        session.Advance(MatchSession.TickSeconds * 1.25);
        Assert.Equal(1, session.Simulation.Tick);
        Assert.Equal(0.25f, session.TickFraction, 3);
    }

    [Fact]
    public void A_long_stall_is_dropped_rather_than_replayed()
    {
        MatchSession session = Start();
        Assert.Equal(MatchSession.MaxTicksPerAdvance, session.Advance(30));
        Assert.Equal(0f, session.TickFraction);
        Assert.Equal(1, session.Advance(MatchSession.TickSeconds));
    }

    [Fact]
    public void Commands_given_while_paused_run_on_resume()
    {
        MatchSession session = Start();
        var results = new List<CommandResult>();
        session.AfterTick += results.AddRange;
        session.Paused = true;
        session.Issue(new PlayerCommand.Surrender(1));
        Assert.Equal(0, session.Advance(1));
        session.Paused = false;
        Assert.Equal(1, session.Advance(1));
        Assert.True(Assert.Single(results).Accepted);
        Assert.Equal(2, session.Simulation.World.WinnerFaction);
        Assert.Equal(0, session.Advance(1));
    }

    [Fact]
    public void Only_the_local_player_can_be_commanded()
    {
        Assert.Throws<ArgumentException>(() => Start().Issue(new PlayerCommand.Surrender(2)));
    }

    [Fact]
    public void Results_leave_out_the_bots_commands()
    {
        MatchSession session = Start(new SimpleBot(2, BotStyle.Gunners));
        int reported = 0;
        session.AfterTick += results => reported += results.Count;
        session.Advance(MatchSession.TickSeconds);
        Assert.Equal(0, reported);
        Assert.NotEmpty(session.FinishReplay().Ticks);
    }

    [Fact]
    public void A_match_against_a_bot_replays_to_the_same_hashes()
    {
        MatchSession session = Start(new SimpleBot(2, BotStyle.Gunners));
        for (int tick = 0; tick < 1500 && !session.Simulation.World.MatchEnded; tick++)
        {
            if (tick == 40)
            {
                session.Issue(new PlayerCommand.Train(1, 1, "gunner"));
            }

            session.Advance(MatchSession.TickSeconds);
        }

        Assert.Null(ReplayPlayer.Verify(session.FinishReplay(), TestContent.Real));
    }
}
