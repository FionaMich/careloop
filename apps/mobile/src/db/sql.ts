/** The slice of expo-sqlite the tables use, so each table module is plain SQL over this and nothing else. */
export interface Sql {
  run(sql: string, params?: (string | number | null)[]): Promise<unknown>;
  all<T>(sql: string, params?: (string | number | null)[]): Promise<T[]>;
}
