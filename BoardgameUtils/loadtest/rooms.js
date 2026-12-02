import http from "k6/http";
import { check } from "k6";

const API = __ENV.API_URL || "https://boardgameutils.onrender.com";
const ROOMS = Number(__ENV.ROOMS || 50);

export const options = {
    vus: ROOMS,
    iterations: ROOMS,
    thresholds: {
        http_req_failed: ["rate==0"],
        http_req_duration: ["p(95)<3000"],
        checks: ["rate==1"],
    },
};

function send(method, path, body, token) {
    return http.request(method, `${API}/api/rooms${path}`, JSON.stringify(body), {
        headers: {
            "Content-Type": "application/json",
            Authorization: `Bearer ${token}`,
        },
    });
}

export default function () {
    const password = `pw-${__VU}-${__ITER}`;

    const created = send("POST", "/create", { name: "Leader", maxPlayerCount: 2, password });
    const code = created.json("data.roomCode");
    const leaderToken = created.json("data.token");

    const joined = send("POST", `/${code}/join`, { name: "Player", password });
    const playerToken = joined.json("data.token");

    send("POST", `/${code}/messages`, { text: "hello" }, leaderToken);
    send("POST", `/${code}/start`, {}, leaderToken);

    for (const token of [leaderToken, playerToken]) {
        const objectives = send("GET", `/${code}/objectives`, null, token).json("data");
        check(objectives, { "got 1 coop and 1 selfish objective": (o) => o.length === 2 && o[0].type !== o[1].type });
        send("POST", `/${code}/selectObjective`, { objectiveId: objectives[0].id }, token);
    }
}
