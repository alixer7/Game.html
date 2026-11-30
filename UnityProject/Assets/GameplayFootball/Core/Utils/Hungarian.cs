// Port of src/misc/hungarian.{h,c}: libhungarian by Cyrill Stachniss, 2004 (a version of the Hungarian method by
// Brian Gerkey), as used by TeamAIController::CalculateDynamicRoles.
//
// Line by line, including the order in which ties are resolved, so the dynamic role assignment matches. The
// original exit(0)s if its self-check fails; the port throws instead.

using System;

namespace GameplayFootball
{
    public sealed class HungarianProblem
    {
        public const int HUNGARIAN_NOT_ASSIGNED = 0;
        public const int HUNGARIAN_ASSIGNED = 1;
        public const int HUNGARIAN_MODE_MINIMIZE_COST = 0;
        public const int HUNGARIAN_MODE_MAXIMIZE_UTIL = 1;

        const int INF = 0x7FFFFFFF;

        public int num_rows;
        public int num_cols;
        public int[][] cost;
        public int[][] assignment;

        public static int[][] array_to_matrix(int[] m, int rows, int cols)
        {
            int[][] r = new int[rows][];
            for (int i = 0; i < rows; i++)
            {
                r[i] = new int[cols];
                for (int j = 0; j < cols; j++) r[i][j] = m[i * cols + j];
            }
            return r;
        }

        public int hungarian_init(int[][] cost_matrix, int rows, int cols, int mode)
        {
            int max_cost = 0;
            int org_cols = cols;
            int org_rows = rows;

            // is the number of cols  not equal to number of rows ?
            // if yes, expand with 0-cols / 0-cols
            rows = Math.Max(cols, rows);
            cols = rows;

            num_rows = rows;
            num_cols = cols;

            cost = new int[rows][];
            assignment = new int[rows][];

            for (int i = 0; i < num_rows; i++)
            {
                cost[i] = new int[cols];
                assignment[i] = new int[cols];
                for (int j = 0; j < num_cols; j++)
                {
                    cost[i][j] = (i < org_rows && j < org_cols) ? cost_matrix[i][j] : 0;
                    assignment[i][j] = 0;
                    if (max_cost < cost[i][j]) max_cost = cost[i][j];
                }
            }

            if (mode == HUNGARIAN_MODE_MAXIMIZE_UTIL)
            {
                for (int i = 0; i < num_rows; i++)
                    for (int j = 0; j < num_cols; j++)
                        cost[i][j] = max_cost - cost[i][j];
            }

            return rows;
        }

        public int hungarian_solve()
        {
            int i, j, m, n, k = 0, l = 0, s, t, q, unmatched, totalCost;

            totalCost = 0;
            m = num_rows;
            n = num_cols;

            int[] col_mate = new int[num_rows];
            int[] unchosen_row = new int[num_rows];
            int[] row_dec = new int[num_rows];
            int[] slack_row = new int[num_rows];

            int[] row_mate = new int[num_cols];
            int[] parent_row = new int[num_cols];
            int[] col_inc = new int[num_cols];
            int[] slack = new int[num_cols];

            for (i = 0; i < num_rows; ++i)
                for (j = 0; j < num_cols; ++j)
                    assignment[i][j] = HUNGARIAN_NOT_ASSIGNED;

            // Begin subtract column minima in order to start with lots of zeroes 12
            for (l = 0; l < n; l++)
            {
                s = cost[0][l];
                for (k = 1; k < m; k++)
                    if (cost[k][l] < s) s = cost[k][l];
                totalCost += s;
                if (s != 0)
                    for (k = 0; k < m; k++) cost[k][l] -= s;
            }
            // End subtract column minima in order to start with lots of zeroes 12

            // Begin initial state 16
            t = 0;
            for (l = 0; l < n; l++)
            {
                row_mate[l] = -1;
                parent_row[l] = -1;
                col_inc[l] = 0;
                slack[l] = INF;
            }
            for (k = 0; k < m; k++)
            {
                s = cost[k][0];
                for (l = 1; l < n; l++)
                    if (cost[k][l] < s) s = cost[k][l];
                row_dec[k] = s;
                for (l = 0; l < n; l++)
                    if (s == cost[k][l] && row_mate[l] < 0)
                    {
                        col_mate[k] = l;
                        row_mate[l] = k;
                        goto row_done;
                    }
                col_mate[k] = -1;
                unchosen_row[t++] = k;
            row_done:
                ;
            }
            // End initial state 16

            // Begin Hungarian algorithm 18
            if (t == 0) goto done;
            unmatched = t;
            while (true)
            {
                q = 0;
                while (true)
                {
                    while (q < t)
                    {
                        // Begin explore node q of the forest 19
                        k = unchosen_row[q];
                        s = row_dec[k];
                        for (l = 0; l < n; l++)
                            if (slack[l] != 0)
                            {
                                int del = cost[k][l] - s + col_inc[l];
                                if (del < slack[l])
                                {
                                    if (del == 0)
                                    {
                                        if (row_mate[l] < 0) goto breakthru;
                                        slack[l] = 0;
                                        parent_row[l] = k;
                                        unchosen_row[t++] = row_mate[l];
                                    }
                                    else
                                    {
                                        slack[l] = del;
                                        slack_row[l] = k;
                                    }
                                }
                            }
                        // End explore node q of the forest 19
                        q++;
                    }

                    // Begin introduce a new zero into the matrix 21
                    s = INF;
                    for (l = 0; l < n; l++)
                        if (slack[l] != 0 && slack[l] < s) s = slack[l];
                    for (q = 0; q < t; q++)
                        row_dec[unchosen_row[q]] += s;
                    for (l = 0; l < n; l++)
                        if (slack[l] != 0)
                        {
                            slack[l] -= s;
                            if (slack[l] == 0)
                            {
                                // Begin look at a new zero 22
                                k = slack_row[l];
                                if (row_mate[l] < 0)
                                {
                                    for (j = l + 1; j < n; j++)
                                        if (slack[j] == 0) col_inc[j] += s;
                                    goto breakthru;
                                }
                                else
                                {
                                    parent_row[l] = k;
                                    unchosen_row[t++] = row_mate[l];
                                }
                                // End look at a new zero 22
                            }
                        }
                        else
                            col_inc[l] += s;
                    // End introduce a new zero into the matrix 21
                }
            breakthru:
                // Begin update the matching 20
                while (true)
                {
                    j = col_mate[k];
                    col_mate[k] = l;
                    row_mate[l] = k;
                    if (j < 0) break;
                    k = parent_row[j];
                    l = j;
                }
                // End update the matching 20
                if (--unmatched == 0) goto done;
                // Begin get ready for another stage 17
                t = 0;
                for (l = 0; l < n; l++)
                {
                    parent_row[l] = -1;
                    slack[l] = INF;
                }
                for (k = 0; k < m; k++)
                    if (col_mate[k] < 0) unchosen_row[t++] = k;
                // End get ready for another stage 17
            }
        done:

            // Begin doublecheck the solution 23
            for (k = 0; k < m; k++)
                for (l = 0; l < n; l++)
                    if (cost[k][l] < row_dec[k] - col_inc[l]) throw new InvalidOperationException("hungarian: check failed");
            for (k = 0; k < m; k++)
            {
                l = col_mate[k];
                if (l < 0 || cost[k][l] != row_dec[k] - col_inc[l]) throw new InvalidOperationException("hungarian: check failed");
            }
            k = 0;
            for (l = 0; l < n; l++)
                if (col_inc[l] != 0) k++;
            if (k > m) throw new InvalidOperationException("hungarian: check failed");
            // End doublecheck the solution 23
            // End Hungarian algorithm 18

            for (i = 0; i < m; ++i) assignment[i][col_mate[i]] = HUNGARIAN_ASSIGNED;
            for (k = 0; k < m; ++k)
                for (l = 0; l < n; ++l)
                    cost[k][l] = cost[k][l] - row_dec[k] + col_inc[l];
            for (i = 0; i < m; i++) totalCost += row_dec[i];
            for (i = 0; i < n; i++) totalCost -= col_inc[i];

            return totalCost;
        }
    }
}
