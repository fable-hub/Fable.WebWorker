import * as A from "./out/a/Worker.js";
import * as B from "./out/b/Worker.js";
import { start } from "./out/Page.js";

window.__fww = { start, a: A.Def, b: B.Def };
