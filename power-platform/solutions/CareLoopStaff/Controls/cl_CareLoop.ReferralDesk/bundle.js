/*
 * ATTENTION: The "eval" devtool has been used (maybe by default in mode: "development").
 * This devtool is neither made for production nor for readable output files.
 * It uses "eval()" calls to create a separate source file in the browser devtools.
 * If you are trying to read the output file, select a different devtool (https://webpack.js.org/configuration/devtool/)
 * or disable the default devtool with "devtool: false".
 * If you are looking for production-ready output files, see mode: "production" (https://webpack.js.org/configuration/mode/).
 */
var pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad;
/******/ (() => { // webpackBootstrap
/******/ 	"use strict";
/******/ 	var __webpack_modules__ = ({

/***/ "./ReferralDesk/ReferralDesk.tsx"
/*!***************************************!*\
  !*** ./ReferralDesk/ReferralDesk.tsx ***!
  \***************************************/
(__unused_webpack_module, __webpack_exports__, __webpack_require__) {

eval("{__webpack_require__.r(__webpack_exports__);\n/* harmony export */ __webpack_require__.d(__webpack_exports__, {\n/* harmony export */   ReferralDesk: () => (/* binding */ ReferralDesk)\n/* harmony export */ });\n/* harmony import */ var react__WEBPACK_IMPORTED_MODULE_0__ = __webpack_require__(/*! react */ \"react\");\n/* harmony import */ var _referrals__WEBPACK_IMPORTED_MODULE_1__ = __webpack_require__(/*! ./referrals */ \"./ReferralDesk/referrals.ts\");\nfunction _slicedToArray(r, e) { return _iterableToArrayLimit(r, e) || _unsupportedIterableToArray(r, e) || _nonIterableRest(); }\nfunction _nonIterableRest() { throw new TypeError(\"Invalid attempt to destructure non-iterable instance.\\nIn order to be iterable, non-array objects must have a [Symbol.iterator]() method.\"); }\nfunction _unsupportedIterableToArray(r, a) { if (r) { if (\"string\" == typeof r) return _arrayLikeToArray(r, a); var t = {}.toString.call(r).slice(8, -1); return \"Object\" === t && r.constructor && (t = r.constructor.name), \"Map\" === t || \"Set\" === t ? Array.from(r) : \"Arguments\" === t || /^(?:Ui|I)nt(?:8|16|32)(?:Clamped)?Array$/.test(t) ? _arrayLikeToArray(r, a) : void 0; } }\nfunction _arrayLikeToArray(r, a) { (null == a || a > r.length) && (a = r.length); for (var e = 0, n = Array(a); e < a; e++) n[e] = r[e]; return n; }\nfunction _iterableToArrayLimit(r, t) { var e = null == r ? null : \"undefined\" != typeof Symbol && r[Symbol.iterator] || r[\"@@iterator\"]; if (Array.isArray(r) && (null == e || e === (\"undefined\" != typeof Symbol && [][Symbol.iterator]) || e === [][\"@@iterator\"])) return r; if (null != e) { var l, n, i, a, u = [], o = !0, f = !1; try { if (i = (e = e.call(r)).next, 0 === t) { if (Object(e) !== e) return; o = !1; } else for (; !(o = (l = i.call(e)).done) && (u.push(l.value), u.length !== t); o = !0); } catch (r) { f = !0, n = r; } finally { try { if (!o && null != e.return && (a = e.return(), Object(a) !== a)) return; } finally { if (f) throw n; } } return u; } }\n;\n\nvar GROUPS = [[\"overdue\", \"Overdue\"], [\"week\", \"Due this week\"], [\"later\", \"Later\"]];\nfunction ReferralDesk(_ref) {\n  var dataset = _ref.dataset,\n    dark = _ref.dark,\n    open = _ref.open;\n  // Recomputed every render: the platform can hand back the same dataset object after a page loads.\n  var now = new Date();\n  var all = dataset.sortedRecordIds.map(id => (0,_referrals__WEBPACK_IMPORTED_MODULE_1__.toReferral)(dataset.records[id])).sort(_referrals__WEBPACK_IMPORTED_MODULE_1__.bySoonest);\n  var groups = GROUPS.map(_ref2 => {\n    var _ref3 = _slicedToArray(_ref2, 2),\n      key = _ref3[0],\n      label = _ref3[1];\n    return {\n      key,\n      label,\n      items: all.filter(r => (0,_referrals__WEBPACK_IMPORTED_MODULE_1__.bucket)(r, now) === key)\n    };\n  });\n  var total = groups.reduce((n, g) => n + g.items.length, 0);\n  var awaiting = groups.reduce((n, g) => n + g.items.filter(r => r.stage === 0).length, 0);\n  return /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"div\", {\n    className: \"cl-rd\",\n    \"data-theme\": dark ? \"dark\" : \"light\"\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"header\", {\n    className: \"cl-rd-head\"\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"div\", null, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"h1\", {\n    className: \"cl-rd-title\"\n  }, total === 0 ? \"No open referrals\" : \"\".concat(total, \" open \").concat(total === 1 ? \"referral\" : \"referrals\")), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"p\", {\n    className: \"cl-rd-sub\"\n  }, groups[0].items.length, \" overdue \\u00B7 \", awaiting, \" waiting for the receiving team to accept. Soonest due first\")), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-rd-synthetic\"\n  }, \"Synthetic data\")), total === 0 && /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"p\", {\n    className: \"cl-rd-empty\"\n  }, \"Every referral has been seen and closed\"), groups.filter(g => g.items.length > 0).map(g => (/*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"section\", {\n    key: g.key,\n    className: \"cl-rd-group is-\".concat(g.key),\n    \"aria-label\": g.label\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"h2\", {\n    className: \"cl-rd-group-title\"\n  }, g.label, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", null, g.items.length)), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"ol\", {\n    className: \"cl-rd-list\"\n  }, g.items.map(r => /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(Item, {\n    key: r.id,\n    r: r,\n    now: now,\n    overdue: g.key === \"overdue\",\n    open: open\n  })))))));\n}\nfunction Item(_ref4) {\n  var r = _ref4.r,\n    now = _ref4.now,\n    overdue = _ref4.overdue,\n    open = _ref4.open;\n  return /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"li\", {\n    className: \"cl-rd-item urgency-\".concat(r.urgency),\n    tabIndex: 0,\n    onClick: () => open(r.id),\n    onKeyDown: e => e.key === \"Enter\" && open(r.id),\n    \"aria-label\": \"Open referral \".concat(r.title)\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"div\", {\n    className: \"cl-rd-what\"\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-rd-name\"\n  }, r.title), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-rd-line2\"\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-rd-mono\",\n    title: r.patientId\n  }, r.patientId.slice(0, 8)), r.sentAt && \" \\xB7 sent \".concat(r.sentAt.toLocaleDateString(\"en-GB\", {\n    day: \"numeric\",\n    month: \"short\"\n  })))), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-rd-urgency\"\n  }, r.urgencyLabel), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(Track, {\n    stage: r.stage\n  }), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-rd-who\"\n  }, r.acceptedBy ? /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-rd-mono\"\n  }, r.acceptedBy.split(\"@\")[0]) : /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-rd-line2\"\n  }, \"Not accepted yet\")), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-rd-due\".concat(overdue ? \" is-late\" : \"\")\n  }, (0,_referrals__WEBPACK_IMPORTED_MODULE_1__.dueText)(r.dueBy, now)));\n}\n// The referral's journey as four stops; filled up to where it is now.\nvar Track = _ref5 => {\n  var stage = _ref5.stage;\n  var _a;\n  return /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-rd-track\",\n    role: \"img\",\n    \"aria-label\": \"Status \".concat((_a = _referrals__WEBPACK_IMPORTED_MODULE_1__.STAGES[stage]) !== null && _a !== void 0 ? _a : \"unknown\")\n  }, _referrals__WEBPACK_IMPORTED_MODULE_1__.STAGES.map((s, i) => (/*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    key: s,\n    className: \"cl-rd-stop\".concat(i < stage ? \" is-done\" : i === stage ? \" is-now\" : \"\")\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"i\", {\n    \"aria-hidden\": \"true\"\n  }), i === stage && /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"b\", null, s)))));\n};\n\n//# sourceURL=webpack://pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad/./ReferralDesk/ReferralDesk.tsx?\n}");

/***/ },

/***/ "./ReferralDesk/index.ts"
/*!*******************************!*\
  !*** ./ReferralDesk/index.ts ***!
  \*******************************/
(__unused_webpack_module, __webpack_exports__, __webpack_require__) {

eval("{__webpack_require__.r(__webpack_exports__);\n/* harmony export */ __webpack_require__.d(__webpack_exports__, {\n/* harmony export */   ReferralDesk: () => (/* binding */ ReferralDesk)\n/* harmony export */ });\n/* harmony import */ var _ReferralDesk__WEBPACK_IMPORTED_MODULE_0__ = __webpack_require__(/*! ./ReferralDesk */ \"./ReferralDesk/ReferralDesk.tsx\");\n/* harmony import */ var react__WEBPACK_IMPORTED_MODULE_1__ = __webpack_require__(/*! react */ \"react\");\n\n\nclass ReferralDesk {\n  init(context) {\n    context.mode.trackContainerResize(true);\n    // The grid pages at 50; the desk groups every open referral, so it loads them all.\n    context.parameters.referrals.paging.setPageSize(250);\n  }\n  updateView(context) {\n    var _a, _b;\n    var dataset = context.parameters.referrals;\n    if (!dataset.loading && dataset.paging.hasNextPage) dataset.paging.loadNextPage();\n    var props = {\n      dataset,\n      dark: (_b = (_a = context.fluentDesignLanguage) === null || _a === void 0 ? void 0 : _a.isDarkTheme) !== null && _b !== void 0 ? _b : false,\n      open: id => void context.navigation.openForm({\n        entityName: dataset.getTargetEntityType(),\n        entityId: id\n      })\n    };\n    return /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_1__.createElement(_ReferralDesk__WEBPACK_IMPORTED_MODULE_0__.ReferralDesk, props);\n  }\n  getOutputs() {\n    return {};\n  }\n  destroy() {\n    // The platform unmounts the React tree of a virtual control; nothing else to release.\n  }\n}\n\n//# sourceURL=webpack://pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad/./ReferralDesk/index.ts?\n}");

/***/ },

/***/ "./ReferralDesk/referrals.ts"
/*!***********************************!*\
  !*** ./ReferralDesk/referrals.ts ***!
  \***********************************/
(__unused_webpack_module, __webpack_exports__, __webpack_require__) {

eval("{__webpack_require__.r(__webpack_exports__);\n/* harmony export */ __webpack_require__.d(__webpack_exports__, {\n/* harmony export */   STAGES: () => (/* binding */ STAGES),\n/* harmony export */   bucket: () => (/* binding */ bucket),\n/* harmony export */   bySoonest: () => (/* binding */ bySoonest),\n/* harmony export */   daysLeft: () => (/* binding */ daysLeft),\n/* harmony export */   dueText: () => (/* binding */ dueText),\n/* harmony export */   toReferral: () => (/* binding */ toReferral)\n/* harmony export */ });\n// Option values share the publisher's 54321 prefix; the last digit is the order in care-coordination.\nvar STAGES = [\"Sent\", \"Accepted\", \"Seen\", \"Closed\"];\nvar URGENCY = [\"routine\", \"soon\", \"urgent\"];\nvar DAY = 86400000;\nvar date = v => v ? new Date(v) : null;\nfunction toReferral(r) {\n  var _a;\n  var text = c => {\n    var _a;\n    return (_a = r.getFormattedValue(c)) !== null && _a !== void 0 ? _a : \"\";\n  };\n  var urgency = r.getValue(\"cl_urgency\");\n  var status = r.getValue(\"cl_status\");\n  return {\n    id: r.getRecordId(),\n    title: text(\"cl_name\"),\n    patientId: text(\"cl_patientid\"),\n    specialty: text(\"cl_specialty\"),\n    urgency: (_a = URGENCY[urgency == null ? 0 : urgency % 10]) !== null && _a !== void 0 ? _a : \"routine\",\n    urgencyLabel: text(\"cl_urgency\") || \"Routine\",\n    stage: status == null ? 0 : status % 10 < STAGES.length ? status % 10 : -1,\n    acceptedBy: text(\"cl_acceptedby\"),\n    sentAt: date(r.getValue(\"cl_sentat\")),\n    dueBy: date(r.getValue(\"cl_dueby\"))\n  };\n}\n// Whole days until due, counted from the coordinator's local midnight so \"today\" stays today all evening.\nfunction daysLeft(due) {\n  var now = arguments.length > 1 && arguments[1] !== undefined ? arguments[1] : new Date();\n  if (!due) return null;\n  var midnight = d => new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();\n  return Math.round((midnight(due) - midnight(now)) / DAY);\n}\nfunction bucket(r) {\n  var now = arguments.length > 1 && arguments[1] !== undefined ? arguments[1] : new Date();\n  var d = daysLeft(r.dueBy, now);\n  if (d == null) return \"later\";\n  return d < 0 ? \"overdue\" : d <= 7 ? \"week\" : \"later\";\n}\nfunction dueText(due) {\n  var now = arguments.length > 1 && arguments[1] !== undefined ? arguments[1] : new Date();\n  var d = daysLeft(due, now);\n  if (d == null) return \"No due date\";\n  if (d < 0) return \"\".concat(-d, \" \").concat(d === -1 ? \"day\" : \"days\", \" overdue\");\n  if (d === 0) return \"Due today\";\n  return \"Due in \".concat(d, \" \").concat(d === 1 ? \"day\" : \"days\");\n}\n// Soonest due first; urgent before routine on the same day.\nvar bySoonest = (a, b) => {\n  var _a, _b, _c, _d;\n  return ((_b = (_a = a.dueBy) === null || _a === void 0 ? void 0 : _a.getTime()) !== null && _b !== void 0 ? _b : Infinity) - ((_d = (_c = b.dueBy) === null || _c === void 0 ? void 0 : _c.getTime()) !== null && _d !== void 0 ? _d : Infinity) || URGENCY.indexOf(b.urgency) - URGENCY.indexOf(a.urgency);\n};\n\n//# sourceURL=webpack://pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad/./ReferralDesk/referrals.ts?\n}");

/***/ },

/***/ "react"
/*!***************************!*\
  !*** external "Reactv16" ***!
  \***************************/
(module) {

module.exports = Reactv16;

/***/ }

/******/ 	});
/************************************************************************/
/******/ 	// The module cache
/******/ 	const __webpack_module_cache__ = {};
/******/ 	
/******/ 	// The require function
/******/ 	function __webpack_require__(moduleId) {
/******/ 		// Check if module is in cache
/******/ 		const cachedModule = __webpack_module_cache__[moduleId];
/******/ 		if (cachedModule !== undefined) {
/******/ 			return cachedModule.exports;
/******/ 		}
/******/ 		// Create a new module (and put it into the cache)
/******/ 		const module = __webpack_module_cache__[moduleId] = {
/******/ 			// no module.id needed
/******/ 			// no module.loaded needed
/******/ 			exports: {}
/******/ 		};
/******/ 	
/******/ 		// Execute the module function
/******/ 		if (!(moduleId in __webpack_modules__)) {
/******/ 			delete __webpack_module_cache__[moduleId];
/******/ 			const e = new Error("Cannot find module '" + moduleId + "'");
/******/ 			e.code = 'MODULE_NOT_FOUND';
/******/ 			throw e;
/******/ 		}
/******/ 		__webpack_modules__[moduleId](module, module.exports, __webpack_require__);
/******/ 	
/******/ 		// Return the exports of the module
/******/ 		return module.exports;
/******/ 	}
/******/ 	
/************************************************************************/
/******/ 	/* webpack/runtime/define property getters */
/******/ 	// define getter/value functions for harmony exports
/******/ 	__webpack_require__.d = (exports, definition) => {
/******/ 		for(var key in definition) {
/******/ 			if(__webpack_require__.o(definition, key) && !__webpack_require__.o(exports, key)) {
/******/ 				Object.defineProperty(exports, key, { enumerable: true, get: definition[key] });
/******/ 			}
/******/ 		}
/******/ 	};
/******/ 	
/******/ 	/* webpack/runtime/hasOwnProperty shorthand */
/******/ 	__webpack_require__.o = (obj, prop) => (Object.prototype.hasOwnProperty.call(obj, prop));
/******/ 	
/******/ 	/* webpack/runtime/make namespace object */
/******/ 	// define __esModule on exports
/******/ 	__webpack_require__.r = (exports) => {
/******/ 		Object.defineProperties(exports, { [Symbol.toStringTag]: { value: 'Module' }, __esModule: { value: true } });
/******/ 	};
/******/ 	
/************************************************************************/
/******/ 	
/******/ 	// startup
/******/ 	// Load entry module and return exports
/******/ 	// This entry module can't be inlined because the eval devtool is used.
/******/ 	let __webpack_exports__ = __webpack_require__("./ReferralDesk/index.ts");
/******/ 	pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad = __webpack_exports__;
/******/ 	
/******/ })()
;
if (window.ComponentFramework && window.ComponentFramework.registerControl) {
	ComponentFramework.registerControl('CareLoop.ReferralDesk', pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad.ReferralDesk);
} else {
	var CareLoop = CareLoop || {};
	CareLoop.ReferralDesk = pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad.ReferralDesk;
	pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad = undefined;
}