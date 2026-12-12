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

/***/ "./Worklist/Worklist.tsx"
/*!*******************************!*\
  !*** ./Worklist/Worklist.tsx ***!
  \*******************************/
(__unused_webpack_module, __webpack_exports__, __webpack_require__) {

eval("{__webpack_require__.r(__webpack_exports__);\n/* harmony export */ __webpack_require__.d(__webpack_exports__, {\n/* harmony export */   Worklist: () => (/* binding */ Worklist)\n/* harmony export */ });\n/* harmony import */ var react__WEBPACK_IMPORTED_MODULE_0__ = __webpack_require__(/*! react */ \"react\");\n/* harmony import */ var _rows__WEBPACK_IMPORTED_MODULE_1__ = __webpack_require__(/*! ./rows */ \"./Worklist/rows.ts\");\nfunction _toArray(r) { return _iterableToArray(r) || _unsupportedIterableToArray(r) || _nonIterableRest(); }\nfunction _iterableToArray(r) { var e = \"undefined\" != typeof Symbol && r[Symbol.iterator] || r[\"@@iterator\"]; if (Array.isArray(r) && (null == e || e === (\"undefined\" != typeof Symbol && [][Symbol.iterator]) || e === [][\"@@iterator\"])) return r; if (null != e) { for (var t, o = [], a = e.call(r); !(t = a.next()).done;) o.push(t.value); return o; } }\nfunction _slicedToArray(r, e) { return _iterableToArrayLimit(r, e) || _unsupportedIterableToArray(r, e) || _nonIterableRest(); }\nfunction _nonIterableRest() { throw new TypeError(\"Invalid attempt to destructure non-iterable instance.\\nIn order to be iterable, non-array objects must have a [Symbol.iterator]() method.\"); }\nfunction _unsupportedIterableToArray(r, a) { if (r) { if (\"string\" == typeof r) return _arrayLikeToArray(r, a); var t = {}.toString.call(r).slice(8, -1); return \"Object\" === t && r.constructor && (t = r.constructor.name), \"Map\" === t || \"Set\" === t ? Array.from(r) : \"Arguments\" === t || /^(?:Ui|I)nt(?:8|16|32)(?:Clamped)?Array$/.test(t) ? _arrayLikeToArray(r, a) : void 0; } }\nfunction _arrayLikeToArray(r, a) { (null == a || a > r.length) && (a = r.length); for (var e = 0, n = Array(a); e < a; e++) n[e] = r[e]; return n; }\nfunction _iterableToArrayLimit(r, t) { var e = null == r ? null : \"undefined\" != typeof Symbol && r[Symbol.iterator] || r[\"@@iterator\"]; if (Array.isArray(r) && (null == e || e === (\"undefined\" != typeof Symbol && [][Symbol.iterator]) || e === [][\"@@iterator\"])) return r; if (null != e) { var l, n, i, a, u = [], o = !0, f = !1; try { if (i = (e = e.call(r)).next, 0 === t) { if (Object(e) !== e) return; o = !1; } else for (; !(o = (l = i.call(e)).done) && (u.push(l.value), u.length !== t); o = !0); } catch (r) { f = !0, n = r; } finally { try { if (!o && null != e.return && (a = e.return(), Object(a) !== a)) return; } finally { if (f) throw n; } } return u; } }\n;\n\nvar FILTERS = [[\"all\", \"All open\"], [\"urgent\", \"Urgent and high\"], [\"unassigned\", \"Unassigned\"]];\nvar BANDS = [[\"urgent\", \"Urgent\", 3], [\"high\", \"High\", 2], [\"medium\", \"Medium\", 1], [\"low\", \"Low\", 0]];\nfunction Worklist(_ref) {\n  var dataset = _ref.dataset,\n    dark = _ref.dark,\n    open = _ref.open;\n  var _React$useState = react__WEBPACK_IMPORTED_MODULE_0__.useState(\"all\"),\n    _React$useState2 = _slicedToArray(_React$useState, 2),\n    filter = _React$useState2[0],\n    setFilter = _React$useState2[1];\n  // Recomputed every render: the platform can hand back the same dataset object after a page loads.\n  var rows = dataset.sortedRecordIds.map(id => (0,_rows__WEBPACK_IMPORTED_MODULE_1__.toRow)(dataset.records[id])).sort(_rows__WEBPACK_IMPORTED_MODULE_1__.byUrgency);\n  var shown = rows.filter(r => (0,_rows__WEBPACK_IMPORTED_MODULE_1__.matches)(r, filter));\n  var bands = BANDS.map(_ref2 => {\n    var _ref3 = _slicedToArray(_ref2, 3),\n      tone = _ref3[0],\n      label = _ref3[1],\n      rank = _ref3[2];\n    return {\n      tone,\n      label,\n      n: rows.filter(r => r.priorityRank === rank).length\n    };\n  });\n  return /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"div\", {\n    className: \"cl-wl\",\n    \"data-theme\": dark ? \"dark\" : \"light\"\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"header\", {\n    className: \"cl-wl-head\"\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"div\", null, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"h1\", {\n    className: \"cl-wl-title\"\n  }, rows.length === 0 ? \"Nothing waiting\" : \"\".concat(rows.length, \" open \").concat(rows.length === 1 ? \"case\" : \"cases\")), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"p\", {\n    className: \"cl-wl-sub\"\n  }, \"Most urgent first, then longest waiting. Patients by id; names stay in the chart\")), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-wl-synthetic\"\n  }, \"Synthetic data\")), rows.length > 0 && (/*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"section\", {\n    className: \"cl-wl-mix\",\n    \"aria-label\": \"Open cases by priority\"\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"div\", {\n    className: \"cl-wl-mix-bar\"\n  }, bands.filter(b => b.n > 0).map(b => (/*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    key: b.tone,\n    className: \"tone-\".concat(b.tone),\n    style: {\n      flexGrow: b.n\n    }\n  })))), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"ul\", {\n    className: \"cl-wl-mix-key\"\n  }, bands.map(b => (/*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"li\", {\n    key: b.tone,\n    className: \"tone-\".concat(b.tone)\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"i\", {\n    \"aria-hidden\": \"true\"\n  }), b.label, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"b\", null, b.n))))))), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"div\", {\n    className: \"cl-wl-bar\",\n    role: \"tablist\",\n    \"aria-label\": \"Filter cases\"\n  }, FILTERS.map(_ref4 => {\n    var _ref5 = _slicedToArray(_ref4, 2),\n      f = _ref5[0],\n      label = _ref5[1];\n    return /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"button\", {\n      key: f,\n      role: \"tab\",\n      \"aria-selected\": filter === f,\n      className: \"cl-wl-tab\",\n      onClick: () => setFilter(f)\n    }, label, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n      className: \"cl-wl-count\"\n    }, rows.filter(r => (0,_rows__WEBPACK_IMPORTED_MODULE_1__.matches)(r, f)).length));\n  })), shown.length === 0 ? (/*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"p\", {\n    className: \"cl-wl-empty\"\n  }, rows.length === 0 ? \"No open cases. Every alert has been closed\" : \"No cases match this filter\")) : (/*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"table\", {\n    className: \"cl-wl-table\"\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"thead\", null, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"tr\", null, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"th\", {\n    scope: \"col\"\n  }, \"Priority\"), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"th\", {\n    scope: \"col\"\n  }, \"Patient\"), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"th\", {\n    scope: \"col\"\n  }, \"Programme\"), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"th\", {\n    scope: \"col\"\n  }, \"Why it is here\"), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"th\", {\n    scope: \"col\"\n  }, \"Owner\"), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"th\", {\n    scope: \"col\",\n    className: \"cl-wl-num\"\n  }, \"Waiting\"))), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"tbody\", null, shown.map(r => /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(CaseRow, {\n    key: r.id,\n    r: r,\n    open: open\n  }))))));\n}\nfunction CaseRow(_ref6) {\n  var r = _ref6.r,\n    open = _ref6.open;\n  var _r$reasons = _toArray(r.reasons),\n    first = _r$reasons[0],\n    rest = _arrayLikeToArray(_r$reasons).slice(1);\n  return /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"tr\", {\n    className: \"cl-wl-row tone-\".concat(r.tone),\n    tabIndex: 0,\n    onClick: () => open(r.id),\n    onKeyDown: e => e.key === \"Enter\" && open(r.id),\n    \"aria-label\": \"Open \".concat(r.reference, \", \").concat(r.priority, \" priority\")\n  }, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"td\", null, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-wl-priority\"\n  }, r.priority)), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"td\", null, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-wl-id\",\n    title: r.patientId\n  }, r.patientId.slice(0, 8)), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-wl-line2\"\n  }, r.reference)), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"td\", null, r.programme, r.tier && /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-wl-line2\"\n  }, r.tier, \" tier\")), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"td\", {\n    className: \"cl-wl-why\"\n  }, first ? (/*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(react__WEBPACK_IMPORTED_MODULE_0__.Fragment, null, /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", null, first.text), first.code && /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"code\", {\n    className: \"cl-wl-code\"\n  }, first.code), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-wl-line2\"\n  }, first.acknowledged ? \"Acknowledged\" : \"Not yet acknowledged\", rest.length > 0 && \" \\xB7 \".concat(rest.length, \" more \").concat(rest.length === 1 ? \"reason\" : \"reasons\")))) : /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-wl-line2\"\n  }, \"No reason recorded\")), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"td\", null, r.assignedTo ? /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-wl-id\"\n  }, r.assignedTo) : /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-wl-unassigned\"\n  }, \"Unassigned\"), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"span\", {\n    className: \"cl-wl-line2\"\n  }, r.state)), /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_0__.createElement(\"td\", {\n    className: \"cl-wl-num\"\n  }, (0,_rows__WEBPACK_IMPORTED_MODULE_1__.age)(r.openedAt)));\n}\n\n//# sourceURL=webpack://pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad/./Worklist/Worklist.tsx?\n}");

/***/ },

/***/ "./Worklist/index.ts"
/*!***************************!*\
  !*** ./Worklist/index.ts ***!
  \***************************/
(__unused_webpack_module, __webpack_exports__, __webpack_require__) {

eval("{__webpack_require__.r(__webpack_exports__);\n/* harmony export */ __webpack_require__.d(__webpack_exports__, {\n/* harmony export */   Worklist: () => (/* binding */ Worklist)\n/* harmony export */ });\n/* harmony import */ var _Worklist__WEBPACK_IMPORTED_MODULE_0__ = __webpack_require__(/*! ./Worklist */ \"./Worklist/Worklist.tsx\");\n/* harmony import */ var react__WEBPACK_IMPORTED_MODULE_1__ = __webpack_require__(/*! react */ \"react\");\n\n\nclass Worklist {\n  init(context) {\n    context.mode.trackContainerResize(true);\n    // The grid pages at 50; the worklist needs every open case to count and sort correctly.\n    context.parameters.cases.paging.setPageSize(250);\n  }\n  updateView(context) {\n    var _a, _b;\n    var dataset = context.parameters.cases;\n    if (!dataset.loading && dataset.paging.hasNextPage) dataset.paging.loadNextPage();\n    var props = {\n      dataset,\n      dark: (_b = (_a = context.fluentDesignLanguage) === null || _a === void 0 ? void 0 : _a.isDarkTheme) !== null && _b !== void 0 ? _b : false,\n      open: id => void context.navigation.openForm({\n        entityName: dataset.getTargetEntityType(),\n        entityId: id\n      })\n    };\n    return /*#__PURE__*/react__WEBPACK_IMPORTED_MODULE_1__.createElement(_Worklist__WEBPACK_IMPORTED_MODULE_0__.Worklist, props);\n  }\n  getOutputs() {\n    return {};\n  }\n  destroy() {\n    this.container = undefined;\n  }\n}\n\n//# sourceURL=webpack://pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad/./Worklist/index.ts?\n}");

/***/ },

/***/ "./Worklist/rows.ts"
/*!**************************!*\
  !*** ./Worklist/rows.ts ***!
  \**************************/
(__unused_webpack_module, __webpack_exports__, __webpack_require__) {

eval("{__webpack_require__.r(__webpack_exports__);\n/* harmony export */ __webpack_require__.d(__webpack_exports__, {\n/* harmony export */   age: () => (/* binding */ age),\n/* harmony export */   byUrgency: () => (/* binding */ byUrgency),\n/* harmony export */   matches: () => (/* binding */ matches),\n/* harmony export */   parseReason: () => (/* binding */ parseReason),\n/* harmony export */   toRow: () => (/* binding */ toRow)\n/* harmony export */ });\n// Option values share the publisher's 54321 prefix; the last digit is the enum order from care-coordination.\nvar PRIORITY_TONE = {\n  0: \"low\",\n  1: \"medium\",\n  2: \"high\",\n  3: \"urgent\"\n};\nvar PRIORITY_RANK = v => v == null ? -1 : v % 10;\n// care-coordination writes each reason as \"Text (RULE-CODE)\" with an optional \" acknowledged\" suffix.\nfunction parseReason(raw) {\n  var s = raw.trim();\n  if (!s) return null;\n  var m = /^(.*?)\\s*\\(([^)]+)\\)\\s*(acknowledged)?$/.exec(s);\n  return m ? {\n    text: m[1],\n    code: m[2],\n    acknowledged: !!m[3]\n  } : {\n    text: s,\n    code: \"\",\n    acknowledged: false\n  };\n}\nfunction toRow(r) {\n  var _a;\n  var text = c => {\n    var _a;\n    return (_a = r.getFormattedValue(c)) !== null && _a !== void 0 ? _a : \"\";\n  };\n  var raw = c => r.getValue(c);\n  var priorityValue = raw(\"cl_priority\");\n  var opened = raw(\"cl_openedat\");\n  return {\n    id: r.getRecordId(),\n    reference: text(\"cl_name\"),\n    priority: text(\"cl_priority\") || \"Unranked\",\n    priorityRank: PRIORITY_RANK(priorityValue),\n    tone: (_a = PRIORITY_TONE[PRIORITY_RANK(priorityValue)]) !== null && _a !== void 0 ? _a : \"neutral\",\n    patientId: text(\"cl_patientid\"),\n    programme: text(\"cl_programme\") || \"Not enrolled\",\n    tier: text(\"cl_tier\"),\n    state: text(\"cl_state\"),\n    assignedTo: text(\"cl_assignedto\"),\n    reasons: text(\"cl_reasonsummary\").split(\";\").map(parseReason).filter(x => x !== null),\n    openedAt: opened ? new Date(opened) : null\n  };\n}\n// Most urgent first, then oldest first: the same order care-coordination serves.\nvar byUrgency = (a, b) => {\n  var _a, _b, _c, _d;\n  return b.priorityRank - a.priorityRank || ((_b = (_a = a.openedAt) === null || _a === void 0 ? void 0 : _a.getTime()) !== null && _b !== void 0 ? _b : 0) - ((_d = (_c = b.openedAt) === null || _c === void 0 ? void 0 : _c.getTime()) !== null && _d !== void 0 ? _d : 0);\n};\nfunction age(from) {\n  var now = arguments.length > 1 && arguments[1] !== undefined ? arguments[1] : new Date();\n  if (!from) return \"\";\n  var minutes = Math.max(0, Math.round((now.getTime() - from.getTime()) / 60000));\n  if (minutes < 60) return \"\".concat(minutes, \" min\");\n  var hours = Math.round(minutes / 60);\n  if (hours < 48) return \"\".concat(hours, \" h\");\n  return \"\".concat(Math.round(hours / 24), \" d\");\n}\nvar matches = (row, filter) => filter === \"all\" || (filter === \"urgent\" ? row.priorityRank >= 2 : !row.assignedTo);\n\n//# sourceURL=webpack://pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad/./Worklist/rows.ts?\n}");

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
/******/ 	let __webpack_exports__ = __webpack_require__("./Worklist/index.ts");
/******/ 	pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad = __webpack_exports__;
/******/ 	
/******/ })()
;
if (window.ComponentFramework && window.ComponentFramework.registerControl) {
	ComponentFramework.registerControl('CareLoop.Worklist', pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad.Worklist);
} else {
	var CareLoop = CareLoop || {};
	CareLoop.Worklist = pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad.Worklist;
	pcf_tools_652ac3f36e1e4bca82eb3c1dc44e6fad = undefined;
}