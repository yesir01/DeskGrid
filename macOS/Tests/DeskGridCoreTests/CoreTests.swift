import DeskGridCore

@main

struct CoreTests {
    static func main() throws {
        let tests = CoreTests()
        checkMagnet()
        try checkFiles()
        try checkMoves()
        try tests.testSweep()
        tests.testReentry()
        tests.testReverse()
        print("OK sweep, reentry, reversal")
    }
    func testSweep() throws {
        let data = try Fixtures.load()
        for scene in data.scenes {
            for items in data.itemsPerGroup {
                let range = Double((items+4)/5)*78+12
                for ms in data.stepMS {
                    for delay in data.hoverCloseMs {
                        var rolls = scene.groups.map { _ in Roll() }
                        var states = scene.groups.map { _ in Hover() }
                        var time = 0.0
                        func advance(_ dt: Double) {
                            let end = time+dt
                            while time < end {
                                time = min(end,time+1/60)
                                for i in rolls.indices {
                                    if states[i].due(time) { rolls[i].aim(40,range:range,now:time) }
                                    rolls[i].tick(time)
                                    precondition((40...40+range).contains(rolls[i].height))
                                }
                            }
                        }
                        for _ in 0..<data.roundTrips {
                            for (point,id) in zip(scene.pointer,scene.order) {
                                let group = scene.groups[id]
                                precondition(point == [group.x+16,group.y+20])
                                for i in states.indices where i != id && states[i].inside {
                                    states[i].leave(now:time,delay:Double(delay)/1000)
                                }
                                states[id].enter()
                                let before = rolls[id].height
                                rolls[id].aim(40+range,range:range,now:time)
                                precondition(rolls[id].height == before)
                                advance(Double(ms)/1000)
                                precondition(rolls[id].height > 40)
                                precondition(rolls[id].target == 40+range)
                            }
                        }
                        for i in states.indices where states[i].inside {
                            states[i].leave(now:time,delay:Double(delay)/1000)
                        }
                        advance(delay == 0 ? 0.65 : 0.9)
                        precondition(rolls.allSatisfy { $0.height == 40 })
                    }
                }
            }
        }
    }
    func testReentry() {
        var h = Hover()
        h.enter()
        h.toggle()
        precondition(h.suppressed)
        h.leave(now:0,delay:0.48)
        h.enter()
        precondition(!h.due(1))
        precondition(!h.suppressed)
    }
    func testReverse() {
        var r = Roll()
        r.aim(340,range:300,now:0)
        r.tick(0.1725)
        precondition(abs(r.height-(40+300*0.48/0.83)) < 0.001)
        for i in 1...500 {
            let t = Double(i)*0.062+0.1725
            r.tick(t)
            let h = r.height
            r.aim(i%2 == 1 ? 40 : 340,range:300,now:t)
            precondition(h == r.height)
        }
        r.tick(33)
        precondition(r.height == 340)
    }
}
